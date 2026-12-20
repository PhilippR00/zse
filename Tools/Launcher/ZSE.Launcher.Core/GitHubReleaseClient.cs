using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace ZSE.Launcher.Core
{
    public sealed class ResolvedReleaseInfo
    {
        public ReleaseManifest Manifest { get; }
        public string PackageDownloadUrl { get; }
        public bool UseOctetStreamAssetAccept { get; }
        public string DeltaIndexDownloadUrl { get; }
        public bool DeltaIndexUseOctetStream { get; }
        public string LauncherDownloadUrl { get; }
        public bool LauncherUseOctetStream { get; }

        public ResolvedReleaseInfo(
            ReleaseManifest manifest,
            string packageDownloadUrl,
            bool useOctetStreamAssetAccept,
            string? deltaIndexDownloadUrl = null,
            bool deltaIndexUseOctetStream = false,
            string? launcherDownloadUrl = null,
            bool launcherUseOctetStream = false)
        {
            Manifest = manifest;
            PackageDownloadUrl = packageDownloadUrl ?? string.Empty;
            UseOctetStreamAssetAccept = useOctetStreamAssetAccept;
            DeltaIndexDownloadUrl = deltaIndexDownloadUrl ?? string.Empty;
            DeltaIndexUseOctetStream = deltaIndexUseOctetStream;
            LauncherDownloadUrl = launcherDownloadUrl ?? string.Empty;
            LauncherUseOctetStream = launcherUseOctetStream;
        }
    }

    public readonly struct RangeDownloadResult
    {
        public bool IsFullContentFallback { get; }
        public byte[] Data { get; }
        public long RangeStart { get; }

        public RangeDownloadResult(bool isFullContentFallback, byte[] data, long rangeStart)
        {
            IsFullContentFallback = isFullContentFallback;
            Data = data;
            RangeStart = rangeStart;
        }
    }

    public readonly struct UpdateProgress
    {
        public string Stage { get; }
        public int Percent { get; }
        public long BytesReceived { get; }
        public long TotalBytes { get; }

        public UpdateProgress(string stage, int percent, long bytesReceived = 0, long totalBytes = 0)
        {
            Stage = stage;
            Percent = Math.Clamp(percent, 0, 100);
            BytesReceived = bytesReceived;
            TotalBytes = totalBytes;
        }
    }

    public interface IReleaseFeedClient
    {
        Task<ResolvedReleaseInfo> GetLatestReleaseAsync(CancellationToken cancellationToken);

        Task DownloadPackageAsync(
            ResolvedReleaseInfo release,
            string destinationFilePath,
            IProgress<UpdateProgress>? progress,
            CancellationToken cancellationToken);

        Task<byte[]> DownloadBytesAsync(
            string url,
            bool useOctetStreamAssetAccept,
            CancellationToken cancellationToken);

        Task DownloadFileAsync(
            string url,
            bool useOctetStreamAssetAccept,
            string destinationFilePath,
            IProgress<UpdateProgress>? progress,
            CancellationToken cancellationToken);

        Task<RangeDownloadResult> DownloadRangeAsync(
            DeltaPackEntry pack,
            long startByte,
            long endByteInclusive,
            CancellationToken cancellationToken);
    }

    /// <summary>
    /// GitHub Releases API client supporting:
    /// - Public repos (browser_download_url + 302 CDN redirects)
    /// - Private repos (Bearer token + application/octet-stream API asset URL -> 302 pre-signed CDN URL without leaking Authorization)
    /// - HTTP 206 Partial Content Range requests with retry &amp; 200 OK full-content fallback.
    /// </summary>
    public sealed class GitHubReleaseClient : IReleaseFeedClient, IDisposable
    {
        private const int MaxRedirects = 5;
        private const int MaxRetryAttempts = 3;

        private readonly LauncherConfig _config;
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;
        private readonly ConcurrentDictionary<string, Dictionary<string, (string Url, bool IsApiAsset)>> _tagAssetCache =
            new ConcurrentDictionary<string, Dictionary<string, (string Url, bool IsApiAsset)>>(StringComparer.OrdinalIgnoreCase);
        private readonly ConcurrentDictionary<string, string> _presignedPackUrlCache =
            new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public GitHubReleaseClient(LauncherConfig config, HttpClient? httpClient = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _config.Normalize();

            if (httpClient != null)
            {
                _httpClient = httpClient;
                _ownsHttpClient = false;
            }
            else
            {
                var handler = new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    PooledConnectionLifetime = TimeSpan.FromMinutes(2),
                    MaxConnectionsPerServer = 8
                };
                _httpClient = new HttpClient(handler) { Timeout = TimeSpan.FromMinutes(10) };
                _ownsHttpClient = true;
            }
        }

        public void Dispose()
        {
            if (_ownsHttpClient)
            {
                _httpClient.Dispose();
            }
        }

        public async Task<ResolvedReleaseInfo> GetLatestReleaseAsync(CancellationToken cancellationToken)
        {
            string latestUrl = $"{_config.ReleaseApiBaseUrl}/repos/{Uri.EscapeDataString(_config.GitHubOwner)}/{Uri.EscapeDataString(_config.GitHubRepo)}/releases/latest";
            string token = _config.ResolveAuthToken();
            bool hasToken = !string.IsNullOrEmpty(token);

            using HttpResponseMessage resp = await SendWithRedirectsAsync(
                HttpMethod.Get,
                latestUrl,
                "application/vnd.github+json",
                token,
                range: null,
                cancellationToken).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            string releaseJson = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using JsonDocument doc = JsonDocument.Parse(releaseJson);
            JsonElement root = doc.RootElement;

            Dictionary<string, (string Url, bool IsApiAsset)> assetMap = ParseAssetsFromRelease(root, hasToken);
            if (root.TryGetProperty("tag_name", out JsonElement tagEl) && !string.IsNullOrWhiteSpace(tagEl.GetString()))
            {
                _tagAssetCache[tagEl.GetString()!] = assetMap;
            }

            if (!assetMap.TryGetValue(_config.ManifestAssetName, out (string Url, bool IsApiAsset) manifestAsset) ||
                string.IsNullOrWhiteSpace(manifestAsset.Url))
            {
                throw new InvalidDataException($"Latest GitHub release is missing '{_config.ManifestAssetName}'.");
            }

            byte[] manifestBytes = await DownloadBytesAsync(
                manifestAsset.Url,
                manifestAsset.IsApiAsset,
                cancellationToken).ConfigureAwait(false);
            string manifestJson = System.Text.Encoding.UTF8.GetString(manifestBytes);

            if (!ReleaseManifest.TryParse(manifestJson, out ReleaseManifest? manifest, out string parseError) || manifest == null)
            {
                throw new InvalidDataException(parseError);
            }

            // Resolve delta index URL (schemaVersion >= 2)
            string deltaIndexUrl = string.Empty;
            bool deltaIndexIsApi = false;
            if (manifest.HasDelta && manifest.Delta != null)
            {
                if (assetMap.TryGetValue(manifest.Delta.IndexFileName, out (string Url, bool IsApiAsset) idxAsset))
                {
                    deltaIndexUrl = idxAsset.Url;
                    deltaIndexIsApi = idxAsset.IsApiAsset;
                }
                else
                {
                    deltaIndexUrl = manifest.Delta.IndexDownloadUrl ?? string.Empty;
                    deltaIndexIsApi = false;
                }

                if (string.IsNullOrWhiteSpace(deltaIndexUrl))
                {
                    throw new InvalidDataException($"Delta index asset '{manifest.Delta.IndexFileName}' not found in GitHub release.");
                }
            }

            // Resolve full ZIP package URL (schemaVersion 1 or transitional -UploadFullZip)
            string packageUrl = string.Empty;
            bool packageIsApi = false;
            if (!string.IsNullOrWhiteSpace(manifest.PackageFileName))
            {
                if (assetMap.TryGetValue(manifest.PackageFileName, out (string Url, bool IsApiAsset) pkgAsset))
                {
                    packageUrl = pkgAsset.Url;
                    packageIsApi = pkgAsset.IsApiAsset;
                }
                else
                {
                    packageUrl = manifest.PackageDownloadUrl ?? string.Empty;
                    packageIsApi = false;
                }
            }

            if (!manifest.HasDelta && string.IsNullOrWhiteSpace(packageUrl))
            {
                throw new InvalidDataException($"Package asset '{manifest.PackageFileName}' not found in GitHub release.");
            }

            // Resolve optional launcher binary URL (may be attached to this release or an earlier release tag)
            string launcherUrl = string.Empty;
            bool launcherIsApi = false;
            if (manifest.Launcher != null && !string.IsNullOrWhiteSpace(manifest.Launcher.AssetName))
            {
                if (assetMap.TryGetValue(manifest.Launcher.AssetName, out (string Url, bool IsApiAsset) launcherAsset) &&
                    (string.IsNullOrWhiteSpace(manifest.Launcher.Version) ||
                     string.Equals(manifest.Launcher.Version, manifest.Version, StringComparison.OrdinalIgnoreCase)))
                {
                    launcherUrl = launcherAsset.Url;
                    launcherIsApi = launcherAsset.IsApiAsset;
                }
                else if (hasToken && !string.IsNullOrWhiteSpace(manifest.Launcher.Version))
                {
                    (string Url, bool IsApiAsset)? resolvedFromTag = await TryResolveTagAssetAsync(
                        "v" + manifest.Launcher.Version.TrimStart('v', 'V'),
                        manifest.Launcher.AssetName,
                        token,
                        cancellationToken).ConfigureAwait(false);
                    if (resolvedFromTag.HasValue)
                    {
                        launcherUrl = resolvedFromTag.Value.Url;
                        launcherIsApi = resolvedFromTag.Value.IsApiAsset;
                    }
                    else
                    {
                        launcherUrl = manifest.Launcher.DownloadUrl ?? string.Empty;
                    }
                }
                else
                {
                    launcherUrl = manifest.Launcher.DownloadUrl ?? string.Empty;
                }
            }

            return new ResolvedReleaseInfo(
                manifest,
                packageUrl,
                packageIsApi,
                deltaIndexUrl,
                deltaIndexIsApi,
                launcherUrl,
                launcherIsApi);
        }

        public async Task DownloadPackageAsync(
            ResolvedReleaseInfo release,
            string destinationFilePath,
            IProgress<UpdateProgress>? progress,
            CancellationToken cancellationToken)
        {
            await DownloadFileAsync(
                release.PackageDownloadUrl,
                release.UseOctetStreamAssetAccept,
                destinationFilePath,
                progress,
                cancellationToken,
                fallbackTotalBytes: release.Manifest.PackageSizeBytes).ConfigureAwait(false);
        }

        public async Task<byte[]> DownloadBytesAsync(
            string url,
            bool useOctetStreamAssetAccept,
            CancellationToken cancellationToken)
        {
            string token = _config.ResolveAuthToken();
            string accept = useOctetStreamAssetAccept ? "application/octet-stream" : "*/*";

            return await ExecuteWithRetryAsync(async ct =>
            {
                using HttpResponseMessage resp = await SendWithRedirectsAsync(
                    HttpMethod.Get,
                    url,
                    accept,
                    token,
                    range: null,
                    ct).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();
                return await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
        }

        public Task DownloadFileAsync(
            string url,
            bool useOctetStreamAssetAccept,
            string destinationFilePath,
            IProgress<UpdateProgress>? progress,
            CancellationToken cancellationToken)
        {
            return DownloadFileAsync(url, useOctetStreamAssetAccept, destinationFilePath, progress, cancellationToken, fallbackTotalBytes: 0);
        }

        private async Task DownloadFileAsync(
            string url,
            bool useOctetStreamAssetAccept,
            string destinationFilePath,
            IProgress<UpdateProgress>? progress,
            CancellationToken cancellationToken,
            long fallbackTotalBytes)
        {
            string token = _config.ResolveAuthToken();
            string accept = useOctetStreamAssetAccept ? "application/octet-stream" : "*/*";

            await ExecuteWithRetryAsync(async ct =>
            {
                using HttpResponseMessage resp = await SendWithRedirectsAsync(
                    HttpMethod.Get,
                    url,
                    accept,
                    token,
                    range: null,
                    ct).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();

                long totalBytes = resp.Content.Headers.ContentLength ?? fallbackTotalBytes;
                string? dir = Path.GetDirectoryName(destinationFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                await using Stream source = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                await using var target = new FileStream(destinationFilePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                byte[] buffer = new byte[81920];
                long received = 0;
                int read;
                while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;

                    int pct = totalBytes > 0
                        ? (int)Math.Clamp((received * 75L) / totalBytes, 10, 80)
                        : 40;
                    progress?.Report(new UpdateProgress("Lade Update-Paket herunter...", pct, received, totalBytes));
                }

                await target.FlushAsync(ct).ConfigureAwait(false);
                return true;
            }, cancellationToken).ConfigureAwait(false);
        }

        public async Task<RangeDownloadResult> DownloadRangeAsync(
            DeltaPackEntry pack,
            long startByte,
            long endByteInclusive,
            CancellationToken cancellationToken)
        {
            if (pack == null) throw new ArgumentNullException(nameof(pack));
            if (startByte < 0 || endByteInclusive < startByte)
            {
                throw new ArgumentOutOfRangeException(nameof(startByte), $"Invalid byte range {startByte}-{endByteInclusive}.");
            }

            long expectedLength = endByteInclusive - startByte + 1;
            string token = _config.ResolveAuthToken();
            bool hasToken = !string.IsNullOrEmpty(token);
            string cacheKey = $"{pack.ReleaseTag}|{pack.AssetName}|{pack.DownloadUrl}";

            return await ExecuteWithRetryAsync(async ct =>
            {
                string requestUrl = pack.DownloadUrl;
                bool useOctetStream = false;
                bool usedCachedPresigned = false;

                if (_presignedPackUrlCache.TryGetValue(cacheKey, out string? cachedPresigned))
                {
                    requestUrl = cachedPresigned;
                    useOctetStream = false;
                    usedCachedPresigned = true;
                }
                else if (hasToken && !string.IsNullOrWhiteSpace(pack.ReleaseTag))
                {
                    (string Url, bool IsApiAsset)? tagAsset = await TryResolveTagAssetAsync(
                        pack.ReleaseTag,
                        pack.AssetName,
                        token,
                        ct).ConfigureAwait(false);
                    if (tagAsset.HasValue)
                    {
                        requestUrl = tagAsset.Value.Url;
                        useOctetStream = tagAsset.Value.IsApiAsset;
                    }
                }

                string effectiveToken = usedCachedPresigned ? string.Empty : token;
                string accept = useOctetStream ? "application/octet-stream" : "*/*";

                (HttpResponseMessage resp, string? redirectedUrl) = await SendWithRedirectsTrackFinalUrlAsync(
                    HttpMethod.Get,
                    requestUrl,
                    accept,
                    effectiveToken,
                    range: (startByte, endByteInclusive),
                    ct).ConfigureAwait(false);

                using (resp)
                {
                    // If a cached pre-signed CDN URL expired (403/410), evict and force retry
                    if (usedCachedPresigned &&
                        (resp.StatusCode == HttpStatusCode.Forbidden || resp.StatusCode == HttpStatusCode.Gone))
                    {
                        _presignedPackUrlCache.TryRemove(cacheKey, out _);
                        throw new HttpRequestException($"Pre-signed pack URL expired ({(int)resp.StatusCode}).", null, resp.StatusCode);
                    }

                    if (resp.StatusCode == HttpStatusCode.PartialContent)
                    {
                        if (!usedCachedPresigned &&
                            !string.IsNullOrWhiteSpace(redirectedUrl) &&
                            !string.Equals(redirectedUrl, requestUrl, StringComparison.Ordinal))
                        {
                            _presignedPackUrlCache[cacheKey] = redirectedUrl;
                        }

                        byte[] data = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
                        if (data.Length != expectedLength)
                        {
                            throw new IOException($"HTTP 206 range length mismatch for '{pack.AssetName}' [{startByte}-{endByteInclusive}]: expected {expectedLength} bytes, got {data.Length}.");
                        }

                        return new RangeDownloadResult(isFullContentFallback: false, data: data, rangeStart: startByte);
                    }

                    if (resp.StatusCode == HttpStatusCode.OK)
                    {
                        // Server ignored Range header and sent the complete pack file — fallback safely
                        byte[] fullData = await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
                        if (fullData.LongLength < endByteInclusive + 1)
                        {
                            throw new IOException($"HTTP 200 fallback payload for '{pack.AssetName}' is shorter ({fullData.LongLength} B) than requested range end ({endByteInclusive + 1} B).");
                        }

                        return new RangeDownloadResult(isFullContentFallback: true, data: fullData, rangeStart: 0);
                    }

                    resp.EnsureSuccessStatusCode();
                    throw new HttpRequestException($"Unexpected status code {(int)resp.StatusCode} downloading range from '{pack.AssetName}'.", null, resp.StatusCode);
                }
            }, cancellationToken).ConfigureAwait(false);
        }

        private async Task<(string Url, bool IsApiAsset)?> TryResolveTagAssetAsync(
            string releaseTag,
            string assetName,
            string token,
            CancellationToken cancellationToken)
        {
            if (!_tagAssetCache.TryGetValue(releaseTag, out Dictionary<string, (string Url, bool IsApiAsset)>? assets))
            {
                string tagUrl = $"{_config.ReleaseApiBaseUrl}/repos/{Uri.EscapeDataString(_config.GitHubOwner)}/{Uri.EscapeDataString(_config.GitHubRepo)}/releases/tags/{Uri.EscapeDataString(releaseTag)}";
                try
                {
                    using HttpResponseMessage resp = await SendWithRedirectsAsync(
                        HttpMethod.Get,
                        tagUrl,
                        "application/vnd.github+json",
                        token,
                        range: null,
                        cancellationToken).ConfigureAwait(false);
                    if (!resp.IsSuccessStatusCode)
                    {
                        return null;
                    }

                    string json = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    using JsonDocument doc = JsonDocument.Parse(json);
                    assets = ParseAssetsFromRelease(doc.RootElement, hasToken: !string.IsNullOrEmpty(token));
                    _tagAssetCache[releaseTag] = assets;
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    return null;
                }
            }

            if (assets != null && assets.TryGetValue(assetName, out (string Url, bool IsApiAsset) found))
            {
                return found;
            }

            return null;
        }

        private static Dictionary<string, (string Url, bool IsApiAsset)> ParseAssetsFromRelease(JsonElement root, bool hasToken)
        {
            var map = new Dictionary<string, (string Url, bool IsApiAsset)>(StringComparer.OrdinalIgnoreCase);
            if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("GitHub release response contains no assets array.");
            }

            foreach (JsonElement asset in assets.EnumerateArray())
            {
                string? name = asset.TryGetProperty("name", out JsonElement nEl) ? nEl.GetString() : null;
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                if (hasToken && asset.TryGetProperty("url", out JsonElement apiUrlEl) && !string.IsNullOrWhiteSpace(apiUrlEl.GetString()))
                {
                    map[name] = (apiUrlEl.GetString()!, true);
                }
                else if (asset.TryGetProperty("browser_download_url", out JsonElement dlUrlEl) && !string.IsNullOrWhiteSpace(dlUrlEl.GetString()))
                {
                    map[name] = (dlUrlEl.GetString()!, false);
                }
            }

            return map;
        }

        private async Task<HttpResponseMessage> SendWithRedirectsAsync(
            HttpMethod method,
            string url,
            string accept,
            string token,
            (long From, long To)? range,
            CancellationToken cancellationToken)
        {
            (HttpResponseMessage resp, _) = await SendWithRedirectsTrackFinalUrlAsync(
                method, url, accept, token, range, cancellationToken).ConfigureAwait(false);
            return resp;
        }

        private async Task<(HttpResponseMessage Response, string FinalUrl)> SendWithRedirectsTrackFinalUrlAsync(
            HttpMethod method,
            string initialUrl,
            string accept,
            string token,
            (long From, long To)? range,
            CancellationToken cancellationToken)
        {
            string currentUrl = initialUrl;
            Uri initialUri = new Uri(initialUrl, UriKind.Absolute);
            string currentToken = token;
            string currentAccept = accept;

            for (int hop = 0; hop <= MaxRedirects; hop++)
            {
                using var req = CreateRequest(method, currentUrl, currentAccept, currentToken, range);
                HttpResponseMessage resp = await _httpClient.SendAsync(
                    req,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken).ConfigureAwait(false);

                if (IsRedirectStatusCode(resp.StatusCode) && resp.Headers.Location != null && hop < MaxRedirects)
                {
                    Uri currentUri = new Uri(currentUrl, UriKind.Absolute);
                    Uri nextUri = resp.Headers.Location.IsAbsoluteUri
                        ? resp.Headers.Location
                        : new Uri(currentUri, resp.Headers.Location);
                    resp.Dispose();

                    // Never leak GitHub Bearer token to third-party / pre-signed CDN hosts!
                    if (!string.Equals(nextUri.Host, initialUri.Host, StringComparison.OrdinalIgnoreCase) ||
                        nextUri.Port != initialUri.Port)
                    {
                        currentToken = string.Empty;
                        currentAccept = "*/*";
                    }

                    currentUrl = nextUri.AbsoluteUri;
                    continue;
                }

                return (resp, currentUrl);
            }

            throw new HttpRequestException($"Too many redirects ({MaxRedirects}) for '{initialUrl}'.");
        }

        private static bool IsRedirectStatusCode(HttpStatusCode code)
        {
            int c = (int)code;
            return c == 301 || c == 302 || c == 303 || c == 307 || c == 308;
        }

        private static HttpRequestMessage CreateRequest(
            HttpMethod method,
            string url,
            string accept,
            string token,
            (long From, long To)? range)
        {
            var req = new HttpRequestMessage(method, url);
            req.Headers.UserAgent.Add(new ProductInfoHeaderValue("ZSE-Launcher", "2.0"));
            if (!string.IsNullOrWhiteSpace(accept))
            {
                req.Headers.Accept.ParseAdd(accept);
            }

            if (!string.IsNullOrEmpty(token))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            if (range.HasValue)
            {
                req.Headers.Range = new RangeHeaderValue(range.Value.From, range.Value.To);
            }

            return req;
        }

        private static async Task<T> ExecuteWithRetryAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken)
        {
            Exception? lastException = null;
            for (int attempt = 1; attempt <= MaxRetryAttempts; attempt++)
            {
                try
                {
                    return await action(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (attempt < MaxRetryAttempts && IsTransientException(ex, cancellationToken))
                {
                    lastException = ex;
                    int delayMs = 150 * attempt * attempt;
                    await Task.Delay(delayMs, cancellationToken).ConfigureAwait(false);
                }
            }

            throw lastException ?? new IOException("Download failed after retries.");
        }

        private static bool IsTransientException(Exception ex, CancellationToken callerToken)
        {
            if (callerToken.IsCancellationRequested)
            {
                return false;
            }

            if (ex is IOException)
            {
                return true;
            }

            if (ex is TaskCanceledException)
            {
                return true;
            }

            if (ex is HttpRequestException httpEx)
            {
                if (!httpEx.StatusCode.HasValue)
                {
                    return true;
                }

                int code = (int)httpEx.StatusCode.Value;
                return code == 403 || code == 408 || code == 410 || code == 429 || (code >= 500 && code <= 599);
            }

            return false;
        }
    }
}

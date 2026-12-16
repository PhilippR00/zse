using System;
using System.IO;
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

        public ResolvedReleaseInfo(ReleaseManifest manifest, string packageDownloadUrl, bool useOctetStreamAssetAccept)
        {
            Manifest = manifest;
            PackageDownloadUrl = packageDownloadUrl;
            UseOctetStreamAssetAccept = useOctetStreamAssetAccept;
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
    }

    /// <summary>
    /// GitHub Releases API client supporting both public repos (browser_download_url)
    /// and private repos (Bearer token + application/octet-stream asset API URL).
    /// </summary>
    public sealed class GitHubReleaseClient : IReleaseFeedClient, IDisposable
    {
        private readonly LauncherConfig _config;
        private readonly HttpClient _httpClient;
        private readonly bool _ownsHttpClient;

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
                _httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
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

            using var req = CreateRequest(HttpMethod.Get, latestUrl, "application/vnd.github+json", token);
            using HttpResponseMessage resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            string releaseJson = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using JsonDocument doc = JsonDocument.Parse(releaseJson);
            JsonElement root = doc.RootElement;

            if (!root.TryGetProperty("assets", out JsonElement assets) || assets.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException("GitHub release response contains no assets array.");
            }

            string? manifestUrl = null;
            bool manifestIsApiAsset = false;

            foreach (JsonElement asset in assets.EnumerateArray())
            {
                string? name = asset.TryGetProperty("name", out JsonElement nEl) ? nEl.GetString() : null;
                if (string.Equals(name, _config.ManifestAssetName, StringComparison.OrdinalIgnoreCase))
                {
                    if (hasToken && asset.TryGetProperty("url", out JsonElement apiUrlEl) && !string.IsNullOrWhiteSpace(apiUrlEl.GetString()))
                    {
                        manifestUrl = apiUrlEl.GetString();
                        manifestIsApiAsset = true;
                    }
                    else if (asset.TryGetProperty("browser_download_url", out JsonElement dlUrlEl))
                    {
                        manifestUrl = dlUrlEl.GetString();
                        manifestIsApiAsset = false;
                    }
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(manifestUrl))
            {
                throw new InvalidDataException($"Latest GitHub release is missing '{_config.ManifestAssetName}'.");
            }

            using var manifestReq = CreateRequest(
                HttpMethod.Get,
                manifestUrl,
                manifestIsApiAsset ? "application/octet-stream" : "application/json",
                token);
            using HttpResponseMessage manifestResp = await _httpClient.SendAsync(manifestReq, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            manifestResp.EnsureSuccessStatusCode();

            string manifestJson = await manifestResp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!ReleaseManifest.TryParse(manifestJson, out ReleaseManifest? manifest, out string parseError) || manifest == null)
            {
                throw new InvalidDataException(parseError);
            }

            // Resolve package download URL from release assets (preferred) or manifest fallback
            string? packageUrl = null;
            bool packageIsApiAsset = false;
            foreach (JsonElement asset in assets.EnumerateArray())
            {
                string? name = asset.TryGetProperty("name", out JsonElement nEl) ? nEl.GetString() : null;
                if (string.Equals(name, manifest.PackageFileName, StringComparison.OrdinalIgnoreCase))
                {
                    if (hasToken && asset.TryGetProperty("url", out JsonElement apiUrlEl) && !string.IsNullOrWhiteSpace(apiUrlEl.GetString()))
                    {
                        packageUrl = apiUrlEl.GetString();
                        packageIsApiAsset = true;
                    }
                    else if (asset.TryGetProperty("browser_download_url", out JsonElement dlUrlEl))
                    {
                        packageUrl = dlUrlEl.GetString();
                        packageIsApiAsset = false;
                    }
                    break;
                }
            }

            if (string.IsNullOrWhiteSpace(packageUrl))
            {
                packageUrl = manifest.PackageDownloadUrl;
                packageIsApiAsset = false;
            }

            if (string.IsNullOrWhiteSpace(packageUrl))
            {
                throw new InvalidDataException($"Package asset '{manifest.PackageFileName}' not found in GitHub release.");
            }

            return new ResolvedReleaseInfo(manifest, packageUrl, packageIsApiAsset);
        }

        public async Task DownloadPackageAsync(
            ResolvedReleaseInfo release,
            string destinationFilePath,
            IProgress<UpdateProgress>? progress,
            CancellationToken cancellationToken)
        {
            string token = _config.ResolveAuthToken();
            string accept = release.UseOctetStreamAssetAccept ? "application/octet-stream" : "*/*";
            using var req = CreateRequest(HttpMethod.Get, release.PackageDownloadUrl, accept, token);
            using HttpResponseMessage resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            long totalBytes = resp.Content.Headers.ContentLength ?? release.Manifest.PackageSizeBytes;
            string? dir = Path.GetDirectoryName(destinationFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            await using Stream source = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var target = new FileStream(destinationFilePath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

            byte[] buffer = new byte[81920];
            long received = 0;
            int read;
            while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                received += read;

                int pct = totalBytes > 0
                    ? (int)Math.Clamp((received * 75L) / totalBytes, 10, 80)
                    : 40;
                progress?.Report(new UpdateProgress("Lade Update-Paket herunter...", pct, received, totalBytes));
            }

            await target.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        private static HttpRequestMessage CreateRequest(HttpMethod method, string url, string accept, string token)
        {
            var req = new HttpRequestMessage(method, url);
            req.Headers.UserAgent.Add(new ProductInfoHeaderValue("ZSE-Launcher", "1.0"));
            req.Headers.Accept.ParseAdd(accept);
            if (!string.IsNullOrEmpty(token))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            }

            return req;
        }
    }
}

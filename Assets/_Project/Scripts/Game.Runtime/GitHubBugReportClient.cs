using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;
using ZSE.Core.Simulation;

namespace ZSE.Game.Runtime
{
    public sealed class BugReportHttpRequest
    {
        public string Method { get; set; } = "GET";
        public string Url { get; set; } = string.Empty;
        public string BodyJson { get; set; } = string.Empty;
        public string AuthorizationToken { get; set; } = string.Empty;
    }

    public sealed class BugReportHttpResponse
    {
        public long StatusCode { get; set; }
        public bool IsSuccess => StatusCode >= 200 && StatusCode < 300 && string.IsNullOrEmpty(TransportError);
        public string Body { get; set; } = string.Empty;
        public string TransportError { get; set; } = string.Empty;
    }

    public interface IBugReportHttpTransport
    {
        IEnumerator SendAsync(BugReportHttpRequest request, Action<BugReportHttpResponse> onCompleted);
    }

    /// <summary>
    /// Default UnityWebRequest HTTP transport for GitHub REST API v2022-11-28.
    /// Zero static mutable state (Unity 6.7 LTS UAL0010/UAL0013 compliant).
    /// </summary>
    public sealed class UnityWebRequestBugReportTransport : IBugReportHttpTransport
    {
        private readonly UTF8Encoding _utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        private readonly int _timeoutSeconds;

        public UnityWebRequestBugReportTransport(int timeoutSeconds = 25)
        {
            _timeoutSeconds = Mathf.Clamp(timeoutSeconds, 5, 120);
        }

        public IEnumerator SendAsync(BugReportHttpRequest request, Action<BugReportHttpResponse> onCompleted)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.Url))
            {
                onCompleted?.Invoke(new BugReportHttpResponse { StatusCode = 0, TransportError = "Ungültige HTTP-Anfrage." });
                yield break;
            }

            using (var webReq = new UnityWebRequest(request.Url, request.Method))
            {
                webReq.timeout = _timeoutSeconds;
                webReq.downloadHandler = new DownloadHandlerBuffer();

                if (!string.IsNullOrEmpty(request.BodyJson))
                {
                    byte[] payload = _utf8NoBom.GetBytes(request.BodyJson);
                    webReq.uploadHandler = new UploadHandlerRaw(payload)
                    {
                        contentType = "application/json; charset=utf-8"
                    };
                }

                webReq.SetRequestHeader("Accept", "application/vnd.github+json");
                webReq.SetRequestHeader("X-GitHub-Api-Version", "2022-11-28");
                webReq.SetRequestHeader("User-Agent", "ZSE-AlphaBugReporter/" + Application.version);
                if (!string.IsNullOrWhiteSpace(request.AuthorizationToken))
                {
                    webReq.SetRequestHeader("Authorization", "Bearer " + request.AuthorizationToken.Trim());
                }

                yield return webReq.SendWebRequest();

                string body = webReq.downloadHandler != null ? (webReq.downloadHandler.text ?? string.Empty) : string.Empty;
                string err = webReq.result == UnityWebRequest.Result.ConnectionError ||
                             webReq.result == UnityWebRequest.Result.DataProcessingError
                    ? (webReq.error ?? "Verbindungsfehler")
                    : string.Empty;

                onCompleted?.Invoke(new BugReportHttpResponse
                {
                    StatusCode = webReq.responseCode,
                    Body = body,
                    TransportError = err
                });
            }
        }
    }

    public sealed class BugReportSubmissionResult
    {
        public bool Succeeded { get; set; }
        public bool SavedLocalFallback { get; set; }
        public string LocalArchivePath { get; set; } = string.Empty;
        public string TicketId { get; set; } = string.Empty;
        public int IssueNumber { get; set; }
        public string IssueHtmlUrl { get; set; } = string.Empty;
        public string ScreenshotRepoPath { get; set; } = string.Empty;
        public string SnapshotRepoPath { get; set; } = string.Empty;
        public string ArtifactsBranch { get; set; } = string.Empty;
        public string StatusMessageDe { get; set; } = string.Empty;
    }

    /// <summary>
    /// GitHub REST uploader implementing the agent-readable Cycling-Projekt (AuditTicketService.cs) pattern:
    /// 1) Ensure target artifacts branch exists (auto-creating from main if needed).
    /// 2) PUT /repos/{owner}/{repo}/contents/tickets/{ticketId}/screenshot.jpg (Base64 JPEG).
    /// 3) PUT /repos/{owner}/{repo}/contents/tickets/{ticketId}/snapshot.json (Base64 UTF-8 JSON).
    /// 4) POST /repos/{owner}/{repo}/issues embedding ![Screenshot](https://github.com/{owner}/{repo}/blob/{branch}/tickets/{ticketId}/screenshot.jpg?raw=true)
    ///    plus exact repo paths, structured telemetry tables, and recent Unity logs.
    /// Always saves a local archive bundle under Application.persistentDataPath/ZSE_BugReports/{ticketId}/ on error or missing token.
    /// </summary>
    public sealed class GitHubBugReportClient
    {
        private readonly IBugReportHttpTransport _transport;
        private readonly BugReportConfigStore _store;
        private readonly UTF8Encoding _utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        public GitHubBugReportClient(IBugReportHttpTransport transport = null, BugReportConfigStore store = null)
        {
            _transport = transport ?? new UnityWebRequestBugReportTransport();
            _store = store ?? new BugReportConfigStore();
        }

        public IEnumerator SubmitAsync(
            BugReportConfig config,
            string resolvedToken,
            BugReportDraft draft,
            GameSnapshotModel snapshot,
            byte[] screenshotJpegBytes,
            Action<string> onProgress,
            Action<BugReportSubmissionResult> onCompleted)
        {
            BugReportConfig cfg = config != null ? config.Clone() : BugReportConfig.CreateDefault();
            BugReportDraft safeDraft = draft ?? new BugReportDraft();
            GameSnapshotModel safeSnap = snapshot ?? new GameSnapshotModel();
            if (string.IsNullOrWhiteSpace(safeSnap.TicketId))
            {
                safeSnap.TicketId = BugReportPayloadBuilder.GenerateTicketId(DateTime.UtcNow, Guid.NewGuid().ToString("N").Substring(0, 6));
            }

            string ticketId = safeSnap.TicketId;
            string snapshotJson = safeDraft.IncludeSnapshot
                ? BugReportPayloadBuilder.SerializeSnapshotJson(safeSnap, resolvedToken)
                : string.Empty;

            var result = new BugReportSubmissionResult
            {
                TicketId = ticketId,
                ArtifactsBranch = cfg.EffectiveArtifactsBranch
            };

            if (!cfg.HasValidTargetRepository())
            {
                SaveFallbackBundle(result, ticketId, screenshotJpegBytes, snapshotJson,
                    BugReportPayloadBuilder.BuildIssueMarkdownBody(safeDraft, safeSnap, null, resolvedToken));
                result.StatusMessageDe = "GitHub-Owner/Repo fehlt — lokal gespeichert: " + result.LocalArchivePath;
                onCompleted?.Invoke(result);
                yield break;
            }

            if (string.IsNullOrWhiteSpace(resolvedToken))
            {
                SaveFallbackBundle(result, ticketId, screenshotJpegBytes, snapshotJson,
                    BugReportPayloadBuilder.BuildIssueMarkdownBody(safeDraft, safeSnap, null, resolvedToken));
                result.StatusMessageDe = "Kein GitHub-Token gesetzt — lokal gesichert unter: " + result.LocalArchivePath;
                onCompleted?.Invoke(result);
                yield break;
            }

            string artOwner = cfg.EffectiveArtifactsOwner;
            string artRepo = cfg.EffectiveArtifactsRepo;
            string artBranch = cfg.EffectiveArtifactsBranch;
            bool needArtifacts = (safeDraft.IncludeScreenshot && screenshotJpegBytes != null && screenshotJpegBytes.Length > 0) ||
                                 (safeDraft.IncludeSnapshot && !string.IsNullOrWhiteSpace(snapshotJson));

            var artifacts = new BugReportArtifactLinks
            {
                ArtifactsOwner = artOwner,
                ArtifactsRepo = artRepo,
                ArtifactsBranch = artBranch
            };

            // 1. Ensure artifacts branch exists (auto-branch from main if missing)
            if (needArtifacts)
            {
                onProgress?.Invoke("Prüfe GitHub-Branch '" + artBranch + "'...");
                bool branchReady = false;
                string branchError = string.Empty;
                yield return EnsureBranchExistsAsync(artOwner, artRepo, artBranch, resolvedToken, (ok, effectiveBranch, err) =>
                {
                    branchReady = ok;
                    artBranch = effectiveBranch;
                    artifacts.ArtifactsBranch = effectiveBranch;
                    result.ArtifactsBranch = effectiveBranch;
                    branchError = err;
                });

                if (!branchReady)
                {
                    SaveFallbackBundle(result, ticketId, screenshotJpegBytes, snapshotJson,
                        BugReportPayloadBuilder.BuildIssueMarkdownBody(safeDraft, safeSnap, null, resolvedToken));
                    result.StatusMessageDe = "GitHub-Branch-Fehler (" + branchError + ") — lokal gesichert.";
                    onCompleted?.Invoke(result);
                    yield break;
                }
            }

            // 2. Upload screenshot.jpg via GitHub Contents API (PUT /repos/{owner}/{repo}/contents/tickets/{ticketId}/screenshot.jpg)
            if (safeDraft.IncludeScreenshot && screenshotJpegBytes != null && screenshotJpegBytes.Length > 0)
            {
                onProgress?.Invoke("Lade Screenshot hoch (Contents API)...");
                string shotRepoPath = BugReportPayloadBuilder.BuildScreenshotRepoPath(ticketId);
                string shotUrl = BugReportPayloadBuilder.BuildContentsApiUrl(artOwner, artRepo, shotRepoPath);
                string shotBase64 = Convert.ToBase64String(screenshotJpegBytes);
                string shotBody = BugReportPayloadBuilder.BuildContentsPutBodyJson(
                    "chore(alpha-bug): attach screenshot for " + ticketId,
                    shotBase64,
                    artBranch);

                BugReportHttpResponse shotResp = null;
                yield return _transport.SendAsync(new BugReportHttpRequest
                {
                    Method = "PUT",
                    Url = shotUrl,
                    BodyJson = shotBody,
                    AuthorizationToken = resolvedToken
                }, r => shotResp = r);

                if (shotResp == null || !shotResp.IsSuccess)
                {
                    string errDetail = FormatHttpError(shotResp);
                    SaveFallbackBundle(result, ticketId, screenshotJpegBytes, snapshotJson,
                        BugReportPayloadBuilder.BuildIssueMarkdownBody(safeDraft, safeSnap, null, resolvedToken));
                    result.StatusMessageDe = "Screenshot-Upload fehlgeschlagen (" + errDetail + ") — lokal gesichert.";
                    onCompleted?.Invoke(result);
                    yield break;
                }

                artifacts.ScreenshotRepoPath = shotRepoPath;
                artifacts.ScreenshotRawUrl = BugReportPayloadBuilder.BuildRawGitHubBlobUrl(artOwner, artRepo, artBranch, shotRepoPath);
                result.ScreenshotRepoPath = shotRepoPath;
            }

            // 3. Upload snapshot.json via GitHub Contents API
            if (safeDraft.IncludeSnapshot && !string.IsNullOrWhiteSpace(snapshotJson))
            {
                onProgress?.Invoke("Lade Game-Snapshot hoch (snapshot.json)...");
                string snapRepoPath = BugReportPayloadBuilder.BuildSnapshotRepoPath(ticketId);
                string snapUrl = BugReportPayloadBuilder.BuildContentsApiUrl(artOwner, artRepo, snapRepoPath);
                string snapBase64 = Convert.ToBase64String(_utf8NoBom.GetBytes(snapshotJson));
                string snapBody = BugReportPayloadBuilder.BuildContentsPutBodyJson(
                    "chore(alpha-bug): attach snapshot for " + ticketId,
                    snapBase64,
                    artBranch);

                BugReportHttpResponse snapResp = null;
                yield return _transport.SendAsync(new BugReportHttpRequest
                {
                    Method = "PUT",
                    Url = snapUrl,
                    BodyJson = snapBody,
                    AuthorizationToken = resolvedToken
                }, r => snapResp = r);

                if (snapResp != null && snapResp.IsSuccess)
                {
                    artifacts.SnapshotRepoPath = snapRepoPath;
                    artifacts.SnapshotRawUrl = BugReportPayloadBuilder.BuildRawGitHubBlobUrl(artOwner, artRepo, artBranch, snapRepoPath);
                    result.SnapshotRepoPath = snapRepoPath;
                }
                else
                {
                    // Non-fatal: inline Markdown snapshot is still embedded directly inside the Issue body.
                    Debug.LogWarning("[ZSE BugReport] snapshot.json Upload übersprungen: " + FormatHttpError(snapResp));
                }
            }

            // 4. Create GitHub Issue via POST /repos/{owner}/{repo}/issues
            onProgress?.Invoke("Erstelle GitHub-Issue...");
            string issueTitle = BugReportPayloadBuilder.BuildIssueTitle(safeDraft, safeSnap);
            string issueMarkdown = BugReportPayloadBuilder.BuildIssueMarkdownBody(safeDraft, safeSnap, artifacts, resolvedToken);
            List<string> labels = BugReportPayloadBuilder.BuildIssueLabels(safeDraft.Category, safeDraft.Severity);
            string issueApiUrl = BugReportPayloadBuilder.BuildIssuesApiUrl(cfg.GitHubOwner, cfg.GitHubRepo);
            string issuePostBody = BugReportPayloadBuilder.BuildIssuePostBodyJson(issueTitle, issueMarkdown, labels);

            BugReportHttpResponse issueResp = null;
            yield return _transport.SendAsync(new BugReportHttpRequest
            {
                Method = "POST",
                Url = issueApiUrl,
                BodyJson = issuePostBody,
                AuthorizationToken = resolvedToken
            }, r => issueResp = r);

            // If labels rejected (422) on a repo where label creation is restricted, retry once without labels.
            if (issueResp != null && issueResp.StatusCode == 422)
            {
                string retryBody = BugReportPayloadBuilder.BuildIssuePostBodyJson(issueTitle, issueMarkdown, null);
                yield return _transport.SendAsync(new BugReportHttpRequest
                {
                    Method = "POST",
                    Url = issueApiUrl,
                    BodyJson = retryBody,
                    AuthorizationToken = resolvedToken
                }, r => issueResp = r);
            }

            if (issueResp == null || !issueResp.IsSuccess)
            {
                string errDetail = FormatHttpError(issueResp);
                SaveFallbackBundle(result, ticketId, screenshotJpegBytes, snapshotJson, issueMarkdown);
                result.StatusMessageDe = "GitHub-Issue fehlgeschlagen (" + errDetail + ") — lokal gesichert.";
                onCompleted?.Invoke(result);
                yield break;
            }

            BugReportPayloadBuilder.TryExtractIssueResponse(issueResp.Body, out int issueNum, out string htmlUrl);
            result.Succeeded = true;
            result.IssueNumber = issueNum;
            result.IssueHtmlUrl = htmlUrl;
            result.StatusMessageDe = issueNum > 0
                ? string.Format(CultureInfo.InvariantCulture, "Issue #{0} erfolgreich erstellt!", issueNum)
                : "GitHub-Issue erfolgreich erstellt!";
            onCompleted?.Invoke(result);
        }

        private IEnumerator EnsureBranchExistsAsync(
            string owner,
            string repo,
            string branch,
            string token,
            Action<bool, string, string> onDone)
        {
            string targetBranch = string.IsNullOrWhiteSpace(branch) ? BugReportConfig.DefaultArtifactsBranch : branch.Trim();
            string checkUrl = BugReportPayloadBuilder.BuildGitRefApiUrl(owner, repo, targetBranch);

            BugReportHttpResponse checkResp = null;
            yield return _transport.SendAsync(new BugReportHttpRequest
            {
                Method = "GET",
                Url = checkUrl,
                AuthorizationToken = token
            }, r => checkResp = r);

            if (checkResp != null && checkResp.IsSuccess)
            {
                onDone?.Invoke(true, targetBranch, string.Empty);
                yield break;
            }

            if (checkResp == null || checkResp.StatusCode != 404)
            {
                onDone?.Invoke(false, targetBranch, FormatHttpError(checkResp));
                yield break;
            }

            // Target branch does not exist yet: resolve 'main' SHA and create it cleanly.
            string mainRefUrl = BugReportPayloadBuilder.BuildGitRefApiUrl(owner, repo, "main");
            BugReportHttpResponse mainResp = null;
            yield return _transport.SendAsync(new BugReportHttpRequest
            {
                Method = "GET",
                Url = mainRefUrl,
                AuthorizationToken = token
            }, r => mainResp = r);

            if (mainResp == null || !mainResp.IsSuccess || !BugReportPayloadBuilder.TryExtractGitRefSha(mainResp.Body, out string mainSha))
            {
                onDone?.Invoke(false, targetBranch, "Basis-Branch 'main' nicht erreichbar (" + FormatHttpError(mainResp) + ")");
                yield break;
            }

            string createUrl = BugReportPayloadBuilder.BuildCreateGitRefApiUrl(owner, repo);
            string createBody = BugReportPayloadBuilder.BuildCreateGitRefBodyJson(targetBranch, mainSha);
            BugReportHttpResponse createResp = null;
            yield return _transport.SendAsync(new BugReportHttpRequest
            {
                Method = "POST",
                Url = createUrl,
                BodyJson = createBody,
                AuthorizationToken = token
            }, r => createResp = r);

            if (createResp != null && (createResp.IsSuccess || createResp.StatusCode == 422))
            {
                onDone?.Invoke(true, targetBranch, string.Empty);
                yield break;
            }

            onDone?.Invoke(false, targetBranch, "Branch '" + targetBranch + "' konnte nicht angelegt werden (" + FormatHttpError(createResp) + ")");
        }

        private void SaveFallbackBundle(
            BugReportSubmissionResult result,
            string ticketId,
            byte[] screenshotJpegBytes,
            string snapshotJson,
            string markdownBody)
        {
            try
            {
                result.LocalArchivePath = _store.SaveLocalArchiveBundle(ticketId, screenshotJpegBytes, snapshotJson, markdownBody);
                result.SavedLocalFallback = true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[ZSE BugReport] Konnte lokales Backup nicht schreiben: " + ex.Message);
            }
        }

        private static string FormatHttpError(BugReportHttpResponse resp)
        {
            if (resp == null) return "Keine Antwort";
            if (!string.IsNullOrWhiteSpace(resp.TransportError)) return resp.TransportError;
            if (resp.StatusCode == 401) return "HTTP 401 (Token ungültig/abgelaufen)";
            if (resp.StatusCode == 403) return "HTTP 403 (PAT braucht Contents: R/W + Issues: R/W)";
            if (resp.StatusCode == 404) return "HTTP 404 (Repo/Branch nicht gefunden)";
            return "HTTP " + resp.StatusCode.ToString(CultureInfo.InvariantCulture);
        }
    }
}

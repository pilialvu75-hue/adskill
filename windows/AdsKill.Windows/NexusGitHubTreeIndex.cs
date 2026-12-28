using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AdsKill.Windows;

// Standalone, direct PUBLIC repository inventory. No browser/session access,
// file reads, audit assertion, UI caller or automatic sharing.
internal sealed class NexusGitHubTreeIndex
{
    internal const int MaxMetadataBytes = 128 * 1024;
    internal const int MaxTreeBytes = 2 * 1024 * 1024;
    internal const int MaxRows = 5000;
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Regex ShaPattern = new(@"\A[a-f0-9]{40}\z", RegexOptions.CultureInvariant);
    private static readonly Regex SensitiveName = new(
        @"(?:^|[._-])(?:secrets?|credentials?|passwords?|tokens?|api[-_]?keys?|private)(?:$|[._-])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private readonly Func<HttpMessageHandler> _handlerFactory;
    private static readonly object Gate = new();
    private static Task<Outcome>? Pending;

    internal enum Stage { Complete, NotAuthorized, InvalidRequest, Busy, Cancelled, Timeout,
        RateLimited, HttpFailure, InvalidResponse, ResponseTooLarge, TransportFailure }
    internal sealed record Entry(string Path, string BlobSha, int Bytes);
    internal sealed record Index(string Repository, string Commit, string TreeSha,
        IReadOnlyList<Entry> Candidates, int Rows, int Directories,
        int ExcludedType, int ExcludedPath, int ExcludedSize)
    {
        internal int FilesRead => 0;
    }
    internal sealed record Outcome(Stage Stage, Index? Inventory = null);
    // Future UI caller must obtain explicit owner consent for the exact repo
    // and commit and supply a thread-safe current authorization check.
    // The owner must cancel Revoked when this scope is withdrawn; otherwise
    // Current still denies subsequent stages, but cannot wake a stalled IO.
    internal sealed record Consent(string Repository, string Commit,
        bool ExplicitPublicLookup, bool Tor, bool PrivateContext,
        CancellationToken Revoked, Func<bool> Current);

    internal NexusGitHubTreeIndex() : this(CreateDirectHandler) { }
    private NexusGitHubTreeIndex(Func<HttpMessageHandler> handlerFactory) => _handlerFactory = handlerFactory;
    // Explicit offline test seam only. Production constructor never accepts a
    // caller-selected destination, proxy, handler, credentials or headers.
    internal static NexusGitHubTreeIndex CreateForTests(Func<HttpMessageHandler> handlerFactory) =>
        new(handlerFactory);

    private static HttpMessageHandler CreateDirectHandler() => new SocketsHttpHandler {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        Proxy = null,
        Credentials = null,
        PreAuthenticate = false,
        AutomaticDecompression = DecompressionMethods.None,
        MaxConnectionsPerServer = 1,
        PooledConnectionLifetime = TimeSpan.Zero,
        ConnectTimeout = Deadline,
        MaxResponseHeadersLength = 32
    };

    private static bool Current(Consent consent,string repository,string commit)
    {
        if (!consent.ExplicitPublicLookup || consent.Tor || consent.PrivateContext ||
            !consent.Revoked.CanBeCanceled || consent.Revoked.IsCancellationRequested ||
            !NexusGroup.RepositoryValid(consent.Repository) || !Sha(consent.Commit) ||
            !consent.Repository.Equals(repository,StringComparison.OrdinalIgnoreCase) ||
            consent.Commit!=commit) return false;
        try { return consent.Current(); } catch { return false; }
    }

    private static bool Sha(string? sha) => sha is not null && ShaPattern.IsMatch(sha);
    private static Outcome Failure(Stage stage) => new(stage);

    internal async Task<Outcome> ReadAsync(string repository, string commit, Consent consent,
        CancellationToken cancel = default)
    {
        if (!NexusGroup.RepositoryValid(repository) || !Sha(commit)) return Failure(Stage.InvalidRequest);
        if (!Current(consent,repository,commit)) return Failure(Stage.NotAuthorized);
        if (cancel.IsCancellationRequested) return Failure(Stage.Cancelled);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancel,consent.Revoked);
        deadline.CancelAfter(Deadline);
        var token = deadline.Token;
        Task<Outcome> actual;
        lock (Gate) {
            // Keep the lease until the actual transport settles, even if a
            // handler/stream ignores cancellation and the caller times out.
            if (Pending is { IsCompleted:false }) return Failure(Stage.Busy);
            if (!Current(consent,repository,commit)) return Failure(Stage.NotAuthorized);
            actual = Task.Run(() => ReadCoreAsync(repository,commit,consent,token));
            Pending = actual;
            _ = actual.ContinueWith(task => {
                if (task.IsFaulted) _ = task.Exception;
                lock (Gate) {
                    if (ReferenceEquals(Pending,task)) Pending=null;
                }
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        try {
            var result = await actual.WaitAsync(deadline.Token).ConfigureAwait(false);
            if (cancel.IsCancellationRequested) return Failure(Stage.Cancelled);
            if (!Current(consent,repository,commit)) return Failure(Stage.NotAuthorized);
            if (deadline.IsCancellationRequested) return Failure(Stage.Timeout);
            return result;
        } catch (OperationCanceledException) {
            if (cancel.IsCancellationRequested) return Failure(Stage.Cancelled);
            return Failure(Current(consent,repository,commit) ? Stage.Timeout : Stage.NotAuthorized);
        } catch {
            return Failure(Stage.TransportFailure);
        }
    }

    private sealed class Rejected(Stage stage) : Exception
    {
        internal Stage Reason { get; } = stage;
    }
    private static void Reject(Stage stage = Stage.InvalidResponse) => throw new Rejected(stage);
    private static void Require(bool ok) { if (!ok) Reject(); }
    private static void Check(Consent consent,string repository,string commit,CancellationToken cancel)
    {
        if (!Current(consent,repository,commit)) Reject(Stage.NotAuthorized);
        cancel.ThrowIfCancellationRequested();
    }

    private async Task<Outcome> ReadCoreAsync(string repository,string commit,Consent consent,
        CancellationToken cancel)
    {
        try {
            Check(consent,repository,commit,cancel);
            using var client = new HttpClient(_handlerFactory(), disposeHandler:true) {
                Timeout = System.Threading.Timeout.InfiniteTimeSpan
            };
            var prefix = "https://api.github.com/repos/";
            using var metadata = await GetJson(client,prefix+repository,MaxMetadataBytes,consent,repository,commit,cancel).ConfigureAwait(false);
            var canonical = ParsePublicMetadata(metadata.RootElement,repository);
            // Construct every URL from the validated requested identity, never
            // from response links, default branches or arbitrary URLs.
            var repo = canonical!;
            var root = prefix+repo;
            using var gitCommit = await GetJson(client,root+"/git/commits/"+commit,MaxMetadataBytes,consent,repo,commit,cancel).ConfigureAwait(false);
            var treeSha = ParseExactCommit(gitCommit.RootElement,commit);
            using var gitTree = await GetJson(client,root+"/git/trees/"+treeSha+"?recursive=1",MaxTreeBytes,consent,repo,commit,cancel).ConfigureAwait(false);
            var inventory = ParseTree(gitTree.RootElement,repo,commit,treeSha,()=>Check(consent,repo,commit,cancel));
            Check(consent,repository,commit,cancel);
            return new(Stage.Complete,inventory);
        } catch (Rejected e) { return Failure(e.Reason); }
        catch (OperationCanceledException) { return Failure(Stage.Timeout); }
        catch (Exception e) when (e is JsonException or DecoderFallbackException or FormatException or InvalidOperationException) {
            return Failure(Stage.InvalidResponse);
        } catch { return Failure(Stage.TransportFailure); }
    }

    private static async Task<JsonDocument> GetJson(HttpClient client,string url,int limit,
        Consent consent,string repository,string commit,CancellationToken cancel)
    {
        Check(consent,repository,commit,cancel);
        using var request = new HttpRequestMessage(HttpMethod.Get,url);
        request.Headers.UserAgent.ParseAdd("AdsKill-Nexus-PublicIndex/1.0");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.Add("X-GitHub-Api-Version","2022-11-28");
        using var response = await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false);
        Check(consent,repository,commit,cancel);
        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            Reject(Stage.RateLimited);
        if (response.StatusCode != HttpStatusCode.OK) Reject(Stage.HttpFailure);
        var headers = response.Content.Headers;
        var contentType=headers.ContentType;
        Require(contentType is not null &&
            (contentType.MediaType?.Equals("application/json",StringComparison.OrdinalIgnoreCase)==true ||
             contentType.MediaType?.Equals("application/vnd.github+json",StringComparison.OrdinalIgnoreCase)==true) &&
            (contentType.CharSet is null || contentType.CharSet.Trim('"').Equals("utf-8",StringComparison.OrdinalIgnoreCase)) &&
            contentType.Parameters.All(p=>p.Name.Equals("charset",StringComparison.OrdinalIgnoreCase)) &&
            contentType.Parameters.Count<=1 &&
            (headers.ContentEncoding.Count==0 || (headers.ContentEncoding.Count==1 &&
             headers.ContentEncoding.Single().Equals("identity",StringComparison.OrdinalIgnoreCase))));
        var declared = headers.ContentLength;
        if (declared.HasValue && declared.Value>limit) Reject(Stage.ResponseTooLarge);
        if (declared.HasValue && declared.Value<=0) Reject();
        // Content-Length is optional; the stream is always bounded including
        // an excess-byte probe. No automatic decompression or retry.
        using var stream=await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
        var bytes=new byte[limit+1];
        var used=0;
        try {
            while (used<bytes.Length) {
                Check(consent,repository,commit,cancel);
                var count=await stream.ReadAsync(bytes.AsMemory(used,bytes.Length-used),cancel).ConfigureAwait(false);
                Check(consent,repository,commit,cancel);
                if (count<0 || count>bytes.Length-used) Reject();
                if (count==0) break;
                used+=count;
            }
            if (used>limit) Reject(Stage.ResponseTooLarge);
            if (used==0 || (declared.HasValue && declared.Value!=used)) Reject();
            var text=StrictUtf8.GetString(bytes,0,used);
            var doc=JsonDocument.Parse(text,new JsonDocumentOptions { MaxDepth=16 });
            try { UniqueProperties(doc.RootElement); return doc; }
            catch { doc.Dispose(); throw; }
        } finally { Array.Clear(bytes); }
    }

    internal static void UniqueProperties(JsonElement element)
    {
        if (element.ValueKind==JsonValueKind.Object) {
            var names=new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in element.EnumerateObject()) {
                Require(names.Add(p.Name));
                UniqueProperties(p.Value);
            }
        } else if (element.ValueKind==JsonValueKind.Array) {
            foreach (var v in element.EnumerateArray()) UniqueProperties(v);
        }
    }
    private static JsonElement Property(JsonElement obj,string key) =>
        obj.ValueKind==JsonValueKind.Object && obj.TryGetProperty(key,out var v) ? v : default;
    private static string? String(JsonElement obj,string key) =>
        Property(obj,key) is var v && v.ValueKind==JsonValueKind.String ? v.GetString() : null;
    private static bool IsFalse(JsonElement obj,string key) => Property(obj,key).ValueKind==JsonValueKind.False;

    private static bool StructuralPath(string? path)
    {
        if (path is null || path.Length is <1 or >1024 || path.Contains('\\')) return false;
        if (path.Any(c=>char.IsControl(c))) return false;
        return path.Split('/').All(p=>p.Length>0 && p is not "." and not "..");
    }
    internal static bool EligiblePath(string repo,string commit,string path)
    {
        if (path.Split('/').Any(p=>SensitiveName.IsMatch(p))) return false;
        return NexusGroup.PublicAuditFileTextSafe(path) &&
            NexusGitHubFile.ParseApi("https://api.github.com/repos/"+repo+"/contents/"+path+"?ref="+commit) is not null;
    }

    internal static string ParsePublicMetadata(JsonElement root,string repository) {
        var canonical=String(root,"full_name");
        Require(canonical is not null && NexusGroup.RepositoryValid(canonical) &&
            canonical.Equals(repository,StringComparison.OrdinalIgnoreCase) &&
            IsFalse(root,"private") && String(root,"visibility")=="public");
        return canonical!;
    }
    internal static string ParseExactCommit(JsonElement root,string commit) {
        var treeSha=String(Property(root,"tree"),"sha");
        Require(String(root,"sha")==commit && Sha(treeSha));
        return treeSha!;
    }
    internal static Index ParseTree(JsonElement root,string repo,string commit,string treeSha,
        Action check)
    {
        var rows=Property(root,"tree");
        Require(String(root,"sha")==treeSha && IsFalse(root,"truncated") &&
            rows.ValueKind==JsonValueKind.Array && rows.GetArrayLength()<=MaxRows);
        var paths=new Dictionary<string,string>(StringComparer.Ordinal);
        var candidates=new List<Entry>();
        int dirs=0,excludedType=0,excludedPath=0,excludedSize=0;
        foreach (var row in rows.EnumerateArray()) {
            check();
            var path=String(row,"path"); var type=String(row,"type");
            var mode=String(row,"mode"); var sha=String(row,"sha");
            Require(StructuralPath(path) && Sha(sha));
            Require(paths.TryAdd(path!,type??""));
            var size=Property(row,"size");
            if (type=="tree" && mode=="040000") {
                Require(size.ValueKind==JsonValueKind.Undefined);
                dirs++; continue;
            }
            if (type=="commit" && mode=="160000") {
                Require(size.ValueKind==JsonValueKind.Undefined);
                excludedType++; continue;
            }
            Require(type=="blob" && mode is "100644" or "100755" or "120000");
            Require(size.ValueKind==JsonValueKind.Number && size.TryGetInt64(out _));
            var length=size.GetInt64();
            Require(length>=0);
            if (mode=="120000") { excludedType++; continue; }
            if (!EligiblePath(repo,commit,path!)) { excludedPath++; continue; }
            if (length==0 || length>NexusGitHubFile.MaxFileBytes) { excludedSize++; continue; }
            candidates.Add(new(path!,sha!,(int)length));
        }
        // Every recursive path must have declared tree parents, never a blob,
        // symlink or submodule masquerading as a traversable directory.
        foreach (var path in paths.Keys) {
            check();
            var end=path.LastIndexOf('/');
            if (end>=0) Require(paths.TryGetValue(path[..end],out var parent) && parent=="tree");
        }
        candidates.Sort((a,b)=>StringComparer.Ordinal.Compare(a.Path,b.Path));
        return new(repo,commit,treeSha,candidates.AsReadOnly(),paths.Count,dirs,excludedType,excludedPath,excludedSize);
    }
}

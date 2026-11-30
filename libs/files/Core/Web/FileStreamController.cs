
namespace Sencilla.Component.Files;

[DisableInjection]
[Route("api/v1/files/stream")]
public class FileStreamController(
    IServiceProvider provider, 
    IReadRepository<File, Guid> fileRepo,
    IFilePathResolver pathResolver) : ApiController(provider)
{
    // TODO: Move to config cache duration
    /// <param name="orig">
    /// With <paramref name="res"/>: a SYSTEM file that has no such copy — one whose copies are not made yet, or a kind
    /// that never gets them (an SVG, a GIF, a video) — is redirected to its original's own address instead of answering
    /// 400, so a caller that cannot know which files have copies asks once. Without it a missing copy stays a 400.
    ///
    /// A user's file never falls back, <paramref name="orig"/> or not: its copies are uploaded with it, so one that is
    /// missing is a broken upload — a 400 the caller shows as such — not a reason to send the full original to a screen.
    ///
    /// A redirect, never the original's bytes: a 2xx at this address is cached as the copy for a year
    /// (<see cref="FileStreamCacheMiddleware"/>), so a 10 MB original answered here would be held under the copy's
    /// address long after the copy exists. The redirect itself is <c>no-store</c> — asked again next time, it finds the
    /// copy — and the original keeps the cache of its own address.
    /// </param>
    [HttpGet, Route("{fileId}")]
    [ResponseCache(Duration = 172000, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> GetFileStream(Guid fileId, int? dim, int? res, CancellationToken token, bool orig = false)
    {
        // Dimension-based lookup (existing behavior)
        if (dim.HasValue)
        {
            var dimFile = await fileRepo.FirstOrDefault(new FileFilter().ByParentId(fileId).ByDimmension(dim), token);
            return await RetriveFileStream(dimFile, token);
        }

        var file = await fileRepo.GetById(fileId, token);
        if (file == null) return NotFound();

        // Resolution-based lookup
        if (res.HasValue)
        {
            if (file.Res == null || !file.Res.ContainsKey(res.Value.ToString()))
                return orig && file.Origin == FileOrigin.System ? RedirectToOriginal() : BadRequest($"File with resolution {res.Value} does not exist.");

            var resPath = pathResolver.GetResolutionPath(file, res.Value);
            var resFile = new File
            {
                Id = file.Id,
                Name = file.Name,
                MimeType = (file.Res.TryGetValue(res.Value.ToString(), out var ri) ? ri?.Ct : null) ?? file.MimeType,
                Path = resPath,
                Storage = file.Storage
            };
            return await RetriveFileStream(resFile, token);
        }
        
        return await RetriveFileStream(file, token);
    }

    // [HttpGet, Route("{fileId}/stream")]
    // public async Task<IActionResult> GetStream(Guid fileId, CancellationToken token)
    // {
    //     var file = await fileRepo.GetById(fileId);
    //     return await RetriveFileStream(file, token);
    // }

    /// <summary>
    /// Delegates to <see cref="DeleteFileHandler"/> — the same implementation the upload route uses,
    /// so there is ONE delete, not two that drift.
    ///
    /// This action used to delete the original blob and row by itself, which left every <c>_dim</c>
    /// variant (blob AND File row) and every <c>_res</c> derivative behind forever, and asked nobody
    /// whether the caller owned the file. The handler takes the variants and the derivatives, raises
    /// <see cref="FileDeletedEvent"/>, and reads/deletes through the repositories — so the
    /// <c>file</c> matrix grant is the authorization: a file the caller cannot read is a 400 here,
    /// not a deletion.
    ///
    /// The handler reads the id off the last path segment, which this route's <c>{fileId}</c> is; it
    /// writes its own status code, hence <see cref="EmptyResult"/>.
    /// </summary>
    [HttpDelete, Route("{fileId}")]
    public async Task<IActionResult> DeleteFile(CancellationToken token)
    {
        var handler = provider.GetRequiredKeyedService<IFileRequestHandler>(IFileRequestHandler.ServiceKey(DeleteFileHandler.Method));
        await handler.Handle(HttpContext, token);
        return new EmptyResult();
    }

    /// <summary>
    /// This address without <c>res</c> and <c>orig</c> — every other query value kept, a cache-busting <c>v</c> among
    /// them — as an uncached redirect. See the <c>orig</c> parameter of <see cref="GetFileStream"/>.
    /// </summary>
    private RedirectResult RedirectToOriginal()
    {
        var query = QueryString.Create(Request.Query.Where(pair =>
            !pair.Key.Equals("res", StringComparison.OrdinalIgnoreCase) && !pair.Key.Equals("orig", StringComparison.OrdinalIgnoreCase)));

        // Set here as well as by FileStreamCacheMiddleware: [ResponseCache] stamps its public freshness before the action
        // runs, and a host without the middleware would cache the redirect for two days.
        Response.Headers.CacheControl = "no-store";
        return Redirect($"{Request.PathBase}{Request.Path}{query}");
    }

    private async Task<IActionResult> RetriveFileStream(File? file, CancellationToken token)
    {
        if (file == null) return NotFound();

        var storage = file.Storage == 0 ? provider.GetService<IFileStorage>() : provider.GetKeyedService<IFileStorage>(file.Storage);
        if (storage == null) return BadRequest($"File Storage is not configured for {file.Storage}");

        var stream = await storage.ReadFileAsync(file, token);
        if (stream == null) return NotFound();

        // Response...
        // With file name we have issue
        // Invalid non-ASCII or control character in header: 0x03C3
        // So for now just replace with '_'
        var fileName = Regex.Replace(file.Name ?? "", @"[^\u0000-\u007F]+", "_");
        Response.Headers.Append("Content-Disposition", $"inline; filename=\"{fileName}\"");
        Response.Headers.Append("X-Content-Type-Options", "nosniff");
        Response.Headers.Append("Accept-Ranges", "bytes");
        return new FileStreamResult(stream, file.MimeType ?? "")
        {
            FileDownloadName = file.Name
        };
    }
}

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Sencilla.Component.Files.Tests;

/// <summary>
/// Tests for <see cref="FileStreamController"/>.
///
/// Covers: resolution stream retrieval, missing resolution returns 400 — or the original when asked with
/// <c>orig</c> — valid resolution returns stream (<c>orig</c> or not),
/// and that DELETE delegates to the one shared <see cref="IFileRequestHandler"/> rather than deleting
/// the original by itself (which used to leak every variant and derivative, and asked nobody).
/// </summary>
public class FileStreamControllerTests
{
    private readonly Mock<IServiceProvider> _provider = new();
    private readonly Mock<IReadRepository<File, Guid>> _fileRepo = new();
    private readonly Mock<IFilePathResolver> _pathResolver = new();
    private readonly Mock<IFileStorage> _storage = new();

    private FileStreamController CreateController()
    {
        _provider.Setup(p => p.GetService(typeof(IFileStorage)))
            .Returns(_storage.Object);

        var controller = new FileStreamController(_provider.Object, _fileRepo.Object, _pathResolver.Object);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };
        return controller;
    }

    [Fact]
    public async Task GetFileStream_WithResThatExists_ReturnsFileStream()
    {
        var fileId = Guid.NewGuid();
        var file = new File
        {
            Id = fileId,
            Name = "photo.jpg",
            MimeType = "image/jpeg",
            Path = "test/photo.jpg",
            Storage = 0,
            Res = new Dictionary<string, ResolutionInfo>
            {
                ["600"] = new ResolutionInfo()
            }
        };

        _fileRepo.Setup(r => r.GetById(fileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(file);
        _pathResolver.Setup(p => p.GetResolutionPath(file, 600)).Returns("test/photo_600.jpg");
        _storage.Setup(s => s.ReadFileAsync(It.Is<File>(f => f.Path == "test/photo_600.jpg"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream(new byte[100]));

        var controller = CreateController();
        var result = await controller.GetFileStream(fileId, dim: null, res: 600, CancellationToken.None);

        Assert.IsType<FileStreamResult>(result);
    }

    [Fact]
    public async Task GetFileStream_WithResThatDoesNotExist_Returns400()
    {
        var fileId = Guid.NewGuid();
        var file = new File
        {
            Id = fileId,
            Name = "photo.jpg",
            Path = "test/photo.jpg",
            Res = new Dictionary<string, ResolutionInfo>
            {
                ["600"] = new ResolutionInfo()
            }
        };

        _fileRepo.Setup(r => r.GetById(fileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(file);

        var controller = CreateController();
        var result = await controller.GetFileStream(fileId, dim: null, res: 999, CancellationToken.None);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        Assert.Contains("999", badRequest.Value!.ToString());
    }

    [Fact]
    public async Task GetFileStream_WithResThatDoesNotExistAndOrig_RedirectsToTheOriginal()
    {
        // an admin's system file whose copies are not made yet
        var fileId = Guid.NewGuid();
        var controller = ControllerForFileWithoutCopies(fileId, "?v=3&res=1600&orig=true");

        var result = await controller.GetFileStream(fileId, dim: null, res: 1600, CancellationToken.None, orig: true);

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal($"/api/v1/files/stream/{fileId}?v=3", redirect.Url);
        Assert.False(redirect.Permanent);
        _storage.Verify(s => s.ReadFileAsync(It.IsAny<File>(), It.IsAny<CancellationToken>()), Times.Never);
        _pathResolver.Verify(p => p.GetResolutionPath(It.IsAny<File>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task GetFileStream_RedirectToTheOriginal_KeepsTheOtherQueryValuesAndDropsResAndOrigInAnyCase()
    {
        var fileId = Guid.NewGuid();
        var controller = ControllerForFileWithoutCopies(fileId, "?Res=320&v=3&ORIG=true&x=a%20b");

        var result = await controller.GetFileStream(fileId, dim: null, res: 320, CancellationToken.None, orig: true);

        Assert.Equal($"/api/v1/files/stream/{fileId}?v=3&x=a%20b", Assert.IsType<RedirectResult>(result).Url);
    }

    [Theory]
    [InlineData(FileOrigin.User)]
    [InlineData(FileOrigin.None)]
    public async Task GetFileStream_WithResThatDoesNotExistAndOrig_ForAFileThatIsNotASystemOne_StaysA400(FileOrigin origin)
    {
        // a customer's photo uploads its copies with it: one that is missing is a broken upload, never a reason for the original
        var fileId = Guid.NewGuid();
        var controller = ControllerForFileWithoutCopies(fileId, "?v=3&res=1600&orig=true", origin);

        var result = await controller.GetFileStream(fileId, dim: null, res: 1600, CancellationToken.None, orig: true);

        Assert.IsType<BadRequestObjectResult>(result);
        _storage.Verify(s => s.ReadFileAsync(It.IsAny<File>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetFileStream_RedirectToTheOriginal_IsNeverCached()
    {
        var fileId = Guid.NewGuid();
        var controller = ControllerForFileWithoutCopies(fileId, "?v=3&res=1280&orig=true");

        await controller.GetFileStream(fileId, dim: null, res: 1280, CancellationToken.None, orig: true);

        Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
    }

    /// <summary>A controller asked for <paramref name="query"/> of a file — a system one unless said — that has no copies at all.</summary>
    private FileStreamController ControllerForFileWithoutCopies(Guid fileId, string query, FileOrigin origin = FileOrigin.System)
    {
        var file = new File
        {
            Id = fileId,
            Name = "corner.png",
            MimeType = "image/png",
            Path = "system/corners/corner.png",
            Origin = origin,
            Storage = 0,
            Res = null
        };
        _fileRepo.Setup(r => r.GetById(fileId, It.IsAny<CancellationToken>())).ReturnsAsync(file);

        var controller = CreateController();
        controller.HttpContext.Request.Path = $"/api/v1/files/stream/{fileId}";
        controller.HttpContext.Request.QueryString = new QueryString(query);
        return controller;
    }

    [Fact]
    public async Task GetFileStream_WithResThatExistsAndOrig_StillReturnsTheCopy()
    {
        var fileId = Guid.NewGuid();
        var file = new File
        {
            Id = fileId,
            Name = "photo.jpg",
            MimeType = "image/jpeg",
            Path = "test/photo.jpg",
            Storage = 0,
            Res = new Dictionary<string, ResolutionInfo>
            {
                ["1600"] = new ResolutionInfo()
            }
        };

        _fileRepo.Setup(r => r.GetById(fileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(file);
        _pathResolver.Setup(p => p.GetResolutionPath(file, 1600)).Returns("test/photo_1600.jpg");
        _storage.Setup(s => s.ReadFileAsync(It.Is<File>(f => f.Path == "test/photo_1600.jpg"), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream(new byte[100]));

        var controller = CreateController();
        var result = await controller.GetFileStream(fileId, dim: null, res: 1600, CancellationToken.None, orig: true);

        Assert.IsType<FileStreamResult>(result);
        _storage.Verify(s => s.ReadFileAsync(It.Is<File>(f => f.Path == "test/photo.jpg"), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetFileStream_WithResButNoResColumn_Returns400()
    {
        var fileId = Guid.NewGuid();
        var file = new File
        {
            Id = fileId,
            Name = "photo.jpg",
            Path = "test/photo.jpg",
            Res = null
        };

        _fileRepo.Setup(r => r.GetById(fileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(file);

        var controller = CreateController();
        var result = await controller.GetFileStream(fileId, dim: null, res: 600, CancellationToken.None);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task GetFileStream_WithResFileNotFound_ReturnsNotFound()
    {
        var fileId = Guid.NewGuid();

        _fileRepo.Setup(r => r.GetById(fileId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((File?)null);

        var controller = CreateController();
        var result = await controller.GetFileStream(fileId, dim: null, res: 600, CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DeleteFile_DelegatesToTheDeleteHandler()
    {
        // A real container, not a mocked IServiceProvider: GetRequiredKeyedService is an extension
        // method over IKeyedServiceProvider, which Moq cannot stand in for.
        var handler = new Mock<IFileRequestHandler>();
        var services = new ServiceCollection();
        services.AddKeyedSingleton(IFileRequestHandler.ServiceKey("DELETE"), handler.Object);

        var controller = new FileStreamController(services.BuildServiceProvider(), _fileRepo.Object, _pathResolver.Object)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };

        var result = await controller.DeleteFile(CancellationToken.None);

        // The handler owns the status code and the whole delete — variants, resolutions, the row and
        // the event — so the action itself must add nothing.
        Assert.IsType<EmptyResult>(result);
        handler.Verify(h => h.Handle(controller.HttpContext, It.IsAny<CancellationToken>()), Times.Once);
        _fileRepo.Verify(r => r.GetById(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetFileStream_WithoutRes_UsesDimLookup()
    {
        var fileId = Guid.NewGuid();
        var file = new File
        {
            Id = Guid.NewGuid(),
            Name = "photo.jpg",
            MimeType = "image/jpeg",
            Path = "test/photo.jpg",
            Storage = 0
        };

        _fileRepo.Setup(r => r.FirstOrDefault(It.IsAny<FileFilter>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(file);
        _storage.Setup(s => s.ReadFileAsync(file, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new MemoryStream(new byte[100]));

        var controller = CreateController();
        var result = await controller.GetFileStream(fileId, dim: 200, res: null, CancellationToken.None);

        Assert.IsType<FileStreamResult>(result);
        _fileRepo.Verify(r => r.FirstOrDefault(It.IsAny<FileFilter>(), It.IsAny<CancellationToken>()), Times.Once);
        _fileRepo.Verify(r => r.GetById(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}

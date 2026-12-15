using System.Text;
using BHMS_Backend.Application.Common.Interfaces;

namespace BHMS_Backend.Infrastructure.IntegrationTests.Storage;

/// <summary>The behavior every file store has against its real service.</summary>
public abstract class FileStoreTests
{
    protected IFileStore Store { get; set; } = null!;

    protected static MemoryStream Bytes(string text) => new(Encoding.UTF8.GetBytes(text));

    protected static async Task<string> ReadAsync(Stream? stream)
    {
        stream.ShouldNotBeNull();
        await using (stream)
        {
            using var reader = new StreamReader(stream);

            return await reader.ReadToEndAsync();
        }
    }

    [Test]
    public async Task ASavedFileShouldBeReadBackAndReplacedUnderTheSameKey()
    {
        var key = $"t/{Guid.NewGuid():N}";
        await Store.SaveAsync(key, Bytes("first"), "image/png");

        (await ReadAsync(await Store.OpenReadAsync(key))).ShouldBe("first");

        await Store.SaveAsync(key, Bytes("second"), "application/pdf");
        (await ReadAsync(await Store.OpenReadAsync(key))).ShouldBe("second");
    }

    [Test]
    public async Task AMissingKeyShouldReadAsNullAndDeleteWithoutError()
    {
        var key = $"t/{Guid.NewGuid():N}";

        (await Store.OpenReadAsync(key)).ShouldBeNull();
        await Store.DeleteAsync(key);

        await Store.SaveAsync(key, Bytes("x"), "image/png");
        await Store.DeleteAsync(key);
        await Store.DeleteAsync(key);
        (await Store.OpenReadAsync(key)).ShouldBeNull();
    }

    [Test]
    public async Task DeleteAfterCommitShouldRemoveEveryKeyAndIgnoreMissingOnes()
    {
        var first = $"t/{Guid.NewGuid():N}";
        var second = $"t/{Guid.NewGuid():N}";
        await Store.SaveAsync(first, Bytes("a"), "image/png");
        await Store.SaveAsync(second, Bytes("b"), "image/png");

        await Store.DeleteAfterCommitAsync([first, $"t/{Guid.NewGuid():N}", second]);

        (await Store.OpenReadAsync(first)).ShouldBeNull();
        (await Store.OpenReadAsync(second)).ShouldBeNull();
    }
}

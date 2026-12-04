namespace FileMover.Core.Tests;

public class SizeFormatTests
{
    [Theory]
    [InlineData(0, "0 bytes")]
    [InlineData(1023, "1023 bytes")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(50L * 1024 * 1024, "50 MB")]
    [InlineData(3L * 1024 * 1024 * 1024 / 2, "1.5 GB")]
    public void Format(long bytes, string expected)
    {
        Assert.Equal(expected, SizeFormat.Format(bytes));
    }
}

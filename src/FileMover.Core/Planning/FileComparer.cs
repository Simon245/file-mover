namespace FileMover.Core.Planning;

/// <summary>Byte-for-byte file comparison that stops at the first difference (D9).</summary>
internal static class FileComparer
{
    private const int BufferSize = 81920;

    /// <summary>
    /// True only if both files exist, are the same size and have identical content.
    /// A file that can't be read counts as different, so it is never skipped as a duplicate by mistake.
    /// </summary>
    public static bool AreIdentical(string pathA, string pathB, CancellationToken cancellationToken)
    {
        try
        {
            var a = new FileInfo(pathA);
            var b = new FileInfo(pathB);
            if (!a.Exists || !b.Exists || a.Length != b.Length)
            {
                return false;
            }

            using var streamA = OpenRead(pathA);
            using var streamB = OpenRead(pathB);
            var bufferA = new byte[BufferSize];
            var bufferB = new byte[BufferSize];
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var readA = streamA.ReadAtLeast(bufferA, BufferSize, throwOnEndOfStream: false);
                var readB = streamB.ReadAtLeast(bufferB, BufferSize, throwOnEndOfStream: false);
                if (readA != readB)
                {
                    return false;
                }

                if (readA == 0)
                {
                    return true;
                }

                if (!bufferA.AsSpan(0, readA).SequenceEqual(bufferB.AsSpan(0, readB)))
                {
                    return false;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, FileOptions.SequentialScan);
}

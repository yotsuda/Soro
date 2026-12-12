namespace Soro;

/// <summary>A file written beside another takes its place: how a book and the data of one are saved.</summary>
static class PutInPlace
{
    /// <summary>
    /// The new file takes the old one's place. Windows may refuse for a moment when something else has the old file open
    /// (a virus scanner looking at what was just written, an indexer): that passes, so it is tried again for a second
    /// before it is given up.
    /// </summary>
    public static void Of(string temp, string target)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temp, target, overwrite: true);
                return;
            }
            catch (Exception e) when (attempt < 20 && e is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(50);
            }
        }
    }
}

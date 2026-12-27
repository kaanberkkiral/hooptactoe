namespace HoopTacToe.Infrastructure.Import;

/// <summary>
/// Resolves relative dataset paths. <c>dotnet run</c> with a launch profile starts in the project folder, not the
/// repository root, so a relative path is looked up in the working directory and then in each parent directory.
/// </summary>
public static class DatasetPaths
{
    public static string Resolve(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (Path.IsPathRooted(path))
        {
            return path;
        }

        for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, path);
            if (File.Exists(candidate) || Directory.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.GetFullPath(path);
    }
}

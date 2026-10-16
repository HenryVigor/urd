internal static class PathUtil {
    public static string Normalize(string path) {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    public static bool IsRoot(string path) {
        return Directory.GetParent(Normalize(path)) == null;
    }
}

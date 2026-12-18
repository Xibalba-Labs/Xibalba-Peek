namespace Xibalbalabs.Peek.Dashboard;

/// <summary>Access to the static dashboard files embedded in this assembly.</summary>
public static class DashboardAssets
{
    private const string Prefix = "Xibalbalabs.Peek.Dashboard.wwwroot.";

    /// <summary>Opens an embedded asset by its path relative to <c>wwwroot</c>, or returns <see langword="null"/> if it does not exist.</summary>
    /// <param name="relativePath">For example <c>index.html</c>.</param>
    public static Stream? Open(string relativePath)
    {
        ArgumentNullException.ThrowIfNull(relativePath);
        var name = relativePath.Trim('/').Replace('/', '.');
        if (name.Length == 0 || name.Contains("..", StringComparison.Ordinal))
        {
            return null;
        }

        return typeof(DashboardAssets).Assembly.GetManifestResourceStream(Prefix + name);
    }
}

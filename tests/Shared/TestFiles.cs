namespace Easy.Template.XCS.TestSupport;

/// <summary>Fixtures shared by every test project (and, as files, by the tests of every language binding).</summary>
internal static class TestFiles
{
    /// <summary>The repository root: the closest folder above the test binaries that holds Easy.Template.XCS.slnx.</summary>
    public static string RepositoryRoot { get; } = FindRepositoryRoot();

    /// <summary>A document template of the original easy-template-x test suite.</summary>
    public static string Template(string name) => Path.Combine(RepositoryRoot, "tests", "fixtures", "files", name);

    /// <summary>An image of the original easy-template-x test suite.</summary>
    public static string Resource(string name) => Path.Combine(RepositoryRoot, "tests", "fixtures", "res", name);

    private static string FindRepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Easy.Template.XCS.slnx")))
                return directory.FullName;
        }
        throw new DirectoryNotFoundException($"No Easy.Template.XCS.slnx above {AppContext.BaseDirectory}.");
    }
}

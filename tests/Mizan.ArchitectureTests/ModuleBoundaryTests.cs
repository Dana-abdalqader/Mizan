using System.Xml.Linq;

namespace Mizan.ArchitectureTests;

/// <summary>
/// Guards the module boundaries at the project-reference level.
/// A module may see another module only through its Contracts project.
/// </summary>
public class ModuleBoundaryTests
{
    private const string SharedKernel = "Mizan.SharedKernel";

    public static TheoryData<string> ModuleProjects() =>
        new(ProjectFiles().Where(p => IsModule(p.Name)).Select(p => p.Name));

    public static TheoryData<string> ContractsProjects() =>
        new(ProjectFiles().Where(p => IsContracts(p.Name)).Select(p => p.Name));

    [Theory]
    [MemberData(nameof(ModuleProjects))]
    public void Module_references_only_contracts_and_shared_kernel(string project)
    {
        var forbidden = ProjectReferences(project)
            .Where(r => r != SharedKernel && !IsContracts(r))
            .ToList();

        Assert.True(forbidden.Count == 0,
            $"{project} must not reference {string.Join(", ", forbidden)}. " +
            "Reference the other module's .Contracts project instead.");
    }

    [Theory]
    [MemberData(nameof(ContractsProjects))]
    public void Contracts_reference_only_shared_kernel(string project)
    {
        var forbidden = ProjectReferences(project).Where(r => r != SharedKernel).ToList();

        Assert.True(forbidden.Count == 0,
            $"{project} must not reference {string.Join(", ", forbidden)}.");
    }

    [Theory]
    [MemberData(nameof(ContractsProjects))]
    public void Contracts_do_not_depend_on_data_access(string project)
    {
        string[] dataAccess = ["Microsoft.EntityFrameworkCore", "Dapper", "Npgsql", "MongoDB."];

        var forbidden = PackageReferences(project)
            .Where(p => dataAccess.Any(d => p.StartsWith(d, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Assert.True(forbidden.Count == 0,
            $"{project} is a public contract and must not use {string.Join(", ", forbidden)}.");
    }

    [Fact]
    public void Shared_kernel_references_no_project()
    {
        Assert.Empty(ProjectReferences(SharedKernel));
    }

    [Fact]
    public void Every_module_has_a_contracts_project()
    {
        var modules = ProjectFiles().Where(p => IsModule(p.Name)).Select(p => p.Name).ToList();
        var contracts = ProjectFiles().Where(p => IsContracts(p.Name)).Select(p => p.Name).ToHashSet();

        Assert.Equal(5, modules.Count);
        Assert.All(modules, m => Assert.Contains($"{m}.Contracts", contracts));
    }

    private static bool IsContracts(string name) => name.EndsWith(".Contracts", StringComparison.Ordinal);

    private static bool IsModule(string name) =>
        !IsContracts(name) && ProjectFiles().Single(p => p.Name == name).Path.Contains(
            $"{Path.DirectorySeparatorChar}Modules{Path.DirectorySeparatorChar}", StringComparison.Ordinal);

    private static IEnumerable<string> ProjectReferences(string project) =>
        Load(project).Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(e.Attribute("Include")!.Value.Replace('\\', '/')));

    private static IEnumerable<string> PackageReferences(string project) =>
        Load(project).Descendants("PackageReference").Select(e => e.Attribute("Include")!.Value);

    private static XDocument Load(string project) =>
        XDocument.Load(ProjectFiles().Single(p => p.Name == project).Path);

    private static IReadOnlyList<(string Name, string Path)> ProjectFiles()
    {
        var src = Path.Combine(RepoRoot(), "src");
        return Directory.GetFiles(src, "*.csproj", SearchOption.AllDirectories)
            .Select(p => (Path.GetFileNameWithoutExtension(p), p))
            .ToList();
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Mizan.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Could not find Mizan.slnx above the test output folder.");
    }
}

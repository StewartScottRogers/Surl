using System.Xml.Linq;

namespace Surl.Protocol.Abstractions;

/// <summary>
/// Guards the base-class-library-only rule (NFR-007): the solution takes one NuGet package,
/// the MSTest meta-package, only test projects reference it, and its version is written once,
/// in the root <c>Directory.Packages.props</c>. The files are read from the repository, so a
/// second package or a new reference fails here the moment it is added. Read are the projects
/// <c>Surl.slnx</c> lists, and every <c>.csproj</c>, <c>.props</c> and <c>.targets</c> file at the
/// root or under the folders that hold those projects; <c>.github</c> is outside the solution.
/// Item, metadata and SDK names are matched ignoring case, as MSBuild matches them. An
/// <c>Import</c> of a file those do not include, or with a property or wildcard in its path,
/// in a <c>.csproj</c>, <c>.props</c> or <c>.targets</c> file fails (Visual Studio shared projects are not built), and so does a <c>#:package</c> or <c>#:sdk</c> directive in a <c>.cs</c> file at the root.
/// </summary>
[TestClass]
public sealed class PackageDependencyTests
{
    private const string OnlyPackage = "MSTest";
    private const string CentralPackageFile = "Directory.Packages.props";
    private const string FileBasedAppsFolder = "FileBasedApps";
    private const string PackageVersion = "PackageVersion";
    private const string PackageReference = "PackageReference";

    /// <summary>
    /// The Native AOT consumer sits outside <c>Surl.slnx</c> with its own empty build files and takes the one package it
    /// validates, <c>Surly.Surl.Api</c> from a local feed, so the package scans leave it out (ADR-0229 decision 2, BL-2931).
    /// </summary>
    private const string AotConsumerFolder = "Application/Surl.Api.AotConsumer/";

    /// <summary>The one MSBuild SDK allowed: it ships in the .NET SDK, so it brings no package in.</summary>
    private const string OnlySdk = "Microsoft.NET.Sdk";

    /// <summary>The MSBuild items that bring a package in, or name a version for one.</summary>
    private static readonly string[] PackageItems =
        [PackageReference, PackageVersion, "GlobalPackageReference", "PackageDownload"];

    [TestMethod]
    public void RootCentralPackageFile_DeclaresMsTestAlone()
    {
        var file = Path.Combine(ProtocolIsolationTests.RepositoryRoot(), CentralPackageFile);

        var violations = RootCentralPackageViolations(XDocument.Load(file));

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void SolutionFolders_HoldNoSecondCentralPackageFile()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();

        var second = SecondCentralPackageFiles(SharedMsBuildFiles(root));

        Assert.IsEmpty(
            second,
            $"Only the root {CentralPackageFile} may declare package versions: " + string.Join(", ", second));
    }

    [TestMethod]
    public void EveryProject_ReferencesOnlyTheAllowedPackage()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();
        var violations = new List<string>();

        foreach (var project in Projects(root))
        {
            violations.AddRange(ProjectViolations(
                Path.GetFileNameWithoutExtension(project), XDocument.Load(Path.Combine(root, project))));
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void EverySharedMsBuildFile_AddsNoPackage()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();
        var violations = new List<string>();

        foreach (var file in SharedMsBuildFiles(root))
        {
            violations.AddRange(SharedFileViolations(file, XDocument.Load(Path.Combine(root, file))));
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void EveryProjectAndSharedMsBuildFile_UsesNoSdkPackage()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();
        var violations = new List<string>();

        foreach (var file in Projects(root).Concat(SharedMsBuildFiles(root)))
        {
            violations.AddRange(SdkViolations(file, XDocument.Load(Path.Combine(root, file))));
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void EveryFileBasedApp_NamesNoPackageOrSdk()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();
        var violations = new List<string>();

        foreach (var app in FileBasedApps(root))
        {
            violations.AddRange(FileBasedAppViolations(Path.GetFileName(app), File.ReadLines(app)));
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void EveryImport_NamesAFileThatIsRead()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();
        var read = Projects(root).Where(path => path.EndsWith(".csproj", StringComparison.Ordinal))
            .Concat(SharedMsBuildFiles(root)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var violations = new List<string>();

        foreach (var file in read)
        {
            violations.AddRange(ImportViolations(file, XDocument.Load(Path.Combine(root, file)), read));
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void FileBasedApps_AreFoundInTheirFolder()
    {
        var apps = FileBasedApps(ProtocolIsolationTests.RepositoryRoot())
            .Select(Path.GetFileName)
            .ToList();

        Assert.Contains("Run-TlsSrpRelay.cs", apps);
    }

    [TestMethod]
    [DataRow("#:package Moq@1.0.0", "#:package")]
    [DataRow("#:PACKAGE Moq", "#:package")]
    [DataRow("  #:sdk Some.Sdk@1.0.0", "#:sdk")]
    [DataRow("#:Sdk Microsoft.NET.Sdk.Web", "#:sdk")]
    public void FileBasedAppViolations_PackageOrSdkDirective_IsReported(string line, string named)
    {
        var violations = FileBasedAppViolations("Run-Some.cs", ["#!/usr/bin/env dotnet", line, "return 0;"]);

        Assert.HasCount(1, violations);
        Assert.Contains("Run-Some.cs", violations[0]);
        Assert.Contains(named, violations[0]);
    }

    [TestMethod]
    [DataRow("#:project Foundation/Surl.Core.UnitLibrary/Surl.Core.UnitLibrary.csproj")]
    [DataRow("#:property PublishAot=false")]
    [DataRow("// #:package Moq")]
    [DataRow("var packages = 0;")]
    public void FileBasedAppViolations_OtherLine_ReportsNothing(string line)
    {
        Assert.IsEmpty(FileBasedAppViolations("Run-Some.cs", [line]));
    }

    [TestMethod]
    [DataRow("""<Import Project="..\Other\Evil.props" />""", "Evil.props")]
    [DataRow("""<Import Project="Packages.cfg" />""", "Packages.cfg")]
    [DataRow("""<Import Project="$(SomeProperty)\x.props" />""", "$(SomeProperty)")]
    [DataRow("""<import project="C:\elsewhere\x.targets" />""", "x.targets")]
    [DataRow("""<Import Project="*.props" />""", "*.props")]
    [DataRow("""<Import Project="../../../outside.props" />""", "outside.props")]
    public void ImportViolations_FileNotRead_IsReported(string import, string named)
    {
        var violations = ImportViolations(
            "Protocols/Directory.Build.props", ImportDocument(import), ["Protocols/Directory.Build.props"]);

        Assert.HasCount(1, violations);
        Assert.Contains("Protocols/Directory.Build.props", violations[0]);
        Assert.Contains(named, violations[0]);
    }

    [TestMethod]
    [DataRow("""<Import Project="Other.props" />""")]
    [DataRow("""<Import Project="$(MSBuildThisFileDirectory)Other.props" />""")]
    [DataRow("""<Import Project="..\Directory.Build.props" />""")]
    [DataRow("""<Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk" />""")]
    [DataRow("""<PropertyGroup><Import>text</Import></PropertyGroup>""")]
    public void ImportViolations_FileRead_ReportsNothing(string import)
    {
        var read = new[] { "Protocols/Directory.Build.props", "Protocols/Other.props", "Directory.Build.props" };

        Assert.IsEmpty(ImportViolations("Protocols/Directory.Build.props", ImportDocument(import), read));
    }

    [TestMethod]
    public void FilesRead_IncludeTheSolutionsProjectsAndItsSharedMsBuildFiles()
    {
        var root = ProtocolIsolationTests.RepositoryRoot();

        var listed = SolutionProjects(root);
        var inFolders = FilesInProjectFolders(root, ".csproj");
        var sharedFiles = SharedMsBuildFiles(root);

        Assert.Contains("Foundation/Surl.Protocol.Abstractions.UnitTests/Surl.Protocol.Abstractions.UnitTests.csproj", listed);
        Assert.Contains("Application/Surl.Console/Surl.Console.csproj", listed);
        Assert.Contains("Application/Surl.Console/Surl.Console.csproj", inFolders);
        Assert.Contains("Directory.Build.props", sharedFiles);
        Assert.Contains(CentralPackageFile, sharedFiles);
        Assert.Contains("FileBasedApps/CurlPortLibcurlReference.targets", sharedFiles);
    }

    [TestMethod]
    public void RootCentralPackageViolations_MsTestAlone_ReportsNothing()
    {
        var file = ItemsDocument("""<PackageVersion Include="MSTest" Version="9.9.9" />""");

        Assert.IsEmpty(RootCentralPackageViolations(file));
    }

    [TestMethod]
    [DataRow("""<PackageVersion Include="MSTest" Version="1.0.0" /><PackageVersion Include="Moq" Version="1.0.0" />""", "Moq")]
    [DataRow("""<PackageVersion Include="MSTest" Version="1.0.0" /><packageversion include="Moq" version="1.0.0" />""", "Moq")]
    [DataRow("""<PackageVersion Include="MSTest;Moq" Version="1.0.0" />""", "Moq")]
    [DataRow("""<PackageVersion Include="Moq" Version="1.0.0" />""", "Moq")]
    [DataRow("""<PackageVersion Include="MSTest" Version="1.0.0" /><PackageVersion Include="mstest" Version="2.0.0" />""", "MSTest, mstest")]
    [DataRow("", "none")]
    [DataRow("""<PackageVersion Include="MSTest" Version="1.0.0" /><GlobalPackageReference Include="Nerdbank" Version="1.0.0" />""", "Nerdbank")]
    public void RootCentralPackageViolations_OtherThanOneMsTestEntry_IsReported(string items, string named)
    {
        var violations = RootCentralPackageViolations(ItemsDocument(items));

        Assert.HasCount(1, violations);
        Assert.Contains(named, violations[0]);
    }

    [TestMethod]
    [DataRow("Directory.Packages.props", 0)]
    [DataRow("Directory.Build.props", 0)]
    [DataRow("Protocols/Directory.Packages.props", 1)]
    [DataRow("Foundation/Surl.Core.UnitLibrary/directory.packages.props", 1)]
    public void SecondCentralPackageFiles_FileBelowTheRoot_IsReported(string file, int expected)
    {
        Assert.HasCount(expected, SecondCentralPackageFiles([file]));
    }

    [TestMethod]
    [DataRow("Surl.Core.UnitTests", """<PackageReference Include="MSTest" />""")]
    [DataRow("Surl.Core.UnitTests", """<ProjectReference Include="..\Other\Other.csproj" />""")]
    [DataRow("Surl.Core.UnitLibrary", """<PackageReference Remove="Moq" />""")]
    public void ProjectViolations_AllowedItems_ReportsNothing(string project, string items)
    {
        Assert.IsEmpty(ProjectViolations(project, ItemsDocument(items)));
    }

    [TestMethod]
    [DataRow("Surl.Core.UnitTests", """<PackageReference Include="MSTest" /><PackageReference Include="Moq" />""", "Moq")]
    [DataRow("Surl.Core.UnitTests", """<PackageReference Include="MSTest; Moq" />""", "Moq")]
    [DataRow("Surl.Core.UnitTests", """<PackageReference Update="Moq" />""", "Moq")]
    [DataRow("Surl.Core.UnitTests", """<PackageReference Include="MSTest" Version="1.0.0" />""", "Version")]
    [DataRow("Surl.Core.UnitTests", """<packagereference Include="MSTest" version="1.0.0" />""", "Version")]
    [DataRow("Surl.Core.UnitTests", """<PackageReference Include="MSTest" VersionOverride="1.0.0" />""", "VersionOverride")]
    [DataRow("Surl.Core.UnitTests", """<PackageReference Include="MSTest"><Version>1.0.0</Version></PackageReference>""", "Version")]
    [DataRow("Surl.Core.UnitTests", """<PackageReference Include="MSTest"><versionoverride>1.0.0</versionoverride></PackageReference>""", "VersionOverride")]
    [DataRow("Surl.Core.UnitTests", """<PackageDownload Include="Moq" Version="[1.0.0]" />""", "PackageDownload")]
    [DataRow("Surl.Core.UnitTests", """<PackageVersion Include="Moq" Version="1.0.0" />""", "PackageVersion")]
    [DataRow("Surl.Core.UnitLibrary", """<PackageReference Include="MSTest" />""", "MSTest")]
    [DataRow("Surl.Console", """<PackageReference Include="Moq" />""", "Moq")]
    [DataRow("Surl.Console", """<packageReference include="Moq" />""", "Moq")]
    public void ProjectViolations_ForbiddenItem_IsReported(string project, string items, string named)
    {
        var violations = ProjectViolations(project, ItemsDocument(items));

        Assert.HasCount(1, violations);
        Assert.Contains(project, violations[0]);
        Assert.Contains(named, violations[0]);
    }

    [TestMethod]
    public void ProjectViolations_FileInTheMsBuildXmlNamespace_IsStillRead()
    {
        var project = XDocument.Parse(
            """
            <Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
              <ItemGroup><PackageReference Include="Moq" /></ItemGroup>
            </Project>
            """);

        Assert.HasCount(1, ProjectViolations("Surl.Core.UnitLibrary", project));
    }

    [TestMethod]
    [DataRow("Directory.Build.props", """<PackageReference Include="MSTest" />""")]
    [DataRow("Directory.Build.props", """<PackageVersion Include="Moq" Version="1.0.0" />""")]
    [DataRow("Directory.Packages.props", """<PackageReference Include="Moq" />""")]
    [DataRow("Protocols/Directory.Build.targets", """<GlobalPackageReference Include="Moq" Version="1.0.0" />""")]
    [DataRow("FileBasedApps/CurlPortLibcurlReference.targets", """<PackageDownload Include="Moq" Version="[1.0.0]" />""")]
    public void SharedFileViolations_PackageItem_IsReported(string file, string items)
    {
        var violations = SharedFileViolations(file, ItemsDocument(items));

        Assert.HasCount(1, violations);
        Assert.Contains(file, violations[0]);
    }

    [TestMethod]
    [DataRow("Directory.Packages.props", """<PackageVersion Include="MSTest" Version="1.0.0" />""")]
    [DataRow("FileBasedApps/CurlPortLibcurlReference.targets", """<Reference Include="Libcurl.dll" />""")]
    public void SharedFileViolations_AllowedItem_ReportsNothing(string file, string items)
    {
        Assert.IsEmpty(SharedFileViolations(file, ItemsDocument(items)));
    }

    [TestMethod]
    [DataRow("""<Project Sdk="Some.Sdk/1.0.0" />""", "Some.Sdk/1.0.0")]
    [DataRow("""<Project Sdk="Microsoft.NET.Sdk;Some.Sdk" />""", "Some.Sdk")]
    [DataRow("""<Project><Sdk Name="Some.Sdk" Version="1.0.0" /></Project>""", "Some.Sdk")]
    [DataRow("""<Project><Import Project="Sdk.props" Sdk="Some.Sdk" /></Project>""", "Some.Sdk")]
    public void SdkViolations_OtherSdk_IsReported(string xml, string named)
    {
        var violations = SdkViolations("Some.csproj", XDocument.Parse(xml));

        Assert.HasCount(1, violations);
        Assert.Contains(named, violations[0]);
    }

    [TestMethod]
    [DataRow("""<Project Sdk="Microsoft.NET.Sdk" />""")]
    [DataRow("""<Project><PropertyGroup><Sdk>text</Sdk></PropertyGroup></Project>""")]
    public void SdkViolations_NoOtherSdk_ReportsNothing(string xml)
    {
        Assert.IsEmpty(SdkViolations("Some.csproj", XDocument.Parse(xml)));
    }

    /// <summary>
    /// Reports what stops the root central package file from declaring exactly one
    /// <c>PackageVersion</c>, <c>MSTest</c>, and no <c>GlobalPackageReference</c>.
    /// </summary>
    private static List<string> RootCentralPackageViolations(XDocument file)
    {
        var violations = new List<string>();
        var versioned = PackageNames(Items(file, PackageVersion));

        if (versioned is not [var only] || !IsOnlyPackage(only))
        {
            var declared = versioned.Count == 0 ? "none" : string.Join(", ", versioned);

            violations.Add(
                $"{CentralPackageFile} must declare one {PackageVersion}, {OnlyPackage}; it declares: {declared}.");
        }

        violations.AddRange(PackageNames(Items(file, "GlobalPackageReference"))
            .Select(name => $"{CentralPackageFile} may declare no GlobalPackageReference: {name}."));

        return violations;
    }

    /// <summary>Returns the central package files other than the one at the repository root.</summary>
    private static List<string> SecondCentralPackageFiles(IEnumerable<string> relativePaths) =>
        relativePaths
            .Where(path => Path.GetFileName(path).Equals(CentralPackageFile, StringComparison.OrdinalIgnoreCase)
                && path != CentralPackageFile)
            .ToList();

    /// <summary>
    /// Reports a project's package items: a production project may have none, and a test
    /// project only a <c>PackageReference</c> to <c>MSTest</c> that names no version.
    /// </summary>
    private static List<string> ProjectViolations(string projectName, XDocument project)
    {
        var violations = new List<string>();

        foreach (var item in PackageItems.SelectMany(kind => Items(project, kind)))
        {
            violations.AddRange(PackageNames([item])
                .Where(name => !IsAllowedReference(projectName, item, name))
                .Select(name => $"{projectName} may not have {item.Name.LocalName} {name}."));

            violations.AddRange(new[] { "Version", "VersionOverride" }
                .Where(metadata => IsPackageReference(item) && HasMetadata(item, metadata))
                .Select(metadata => $"{projectName} may not set {metadata} on a {PackageReference}."));
        }

        return violations;
    }

    /// <summary>
    /// Reports the package items of a shared MSBuild file. The one allowed is a
    /// <c>PackageVersion</c> in the root central package file, which
    /// <see cref="RootCentralPackageViolations"/> judges.
    /// </summary>
    private static List<string> SharedFileViolations(string relativePath, XDocument file) =>
        PackageItems
            .Where(kind => !(kind == PackageVersion && relativePath == CentralPackageFile))
            .SelectMany(kind => PackageNames(Items(file, kind))
                .Select(name => $"{relativePath} may not have {kind} {name}."))
            .ToList();

    /// <summary>
    /// Reports each MSBuild SDK other than <c>Microsoft.NET.Sdk</c> the file names, in an
    /// <c>Sdk</c> attribute or an <c>Sdk</c> element: MSBuild fetches such an SDK as a package.
    /// </summary>
    private static List<string> SdkViolations(string relativePath, XDocument file)
    {
        var inAttributes = file.Descendants()
            .Select(element => AttributeValue(element, "Sdk") ?? string.Empty);
        var inElements = file.Root!.Elements()
            .Where(element => IsNamed(element.Name, "Sdk"))
            .Select(element => AttributeValue(element, "Name") ?? string.Empty);

        return inAttributes.Concat(inElements)
            .SelectMany(SplitList)
            .Where(sdk => !sdk.Equals(OnlySdk, StringComparison.OrdinalIgnoreCase))
            .Select(sdk => $"{relativePath} may not use the MSBuild SDK {sdk}.")
            .ToList();
    }

    /// <summary>
    /// Reports each <c>#:package</c> or <c>#:sdk</c> directive in a file-based app: the .NET SDK
    /// fetches the package or SDK the directive names.
    /// </summary>
    private static List<string> FileBasedAppViolations(string relativePath, IEnumerable<string> lines) =>
        lines
            .Select(line => line.TrimStart())
            .SelectMany(line => new[] { "#:package", "#:sdk" }
                .Where(directive => line.StartsWith(directive + " ", StringComparison.OrdinalIgnoreCase)
                    || line.Equals(directive, StringComparison.OrdinalIgnoreCase))
                .Select(directive => $"{relativePath} may not have a {directive} directive: {line}"))
            .ToList();

    /// <summary>
    /// Reports each <c>Import</c> that names a file <c>PackageDependencyTests</c> does not read:
    /// one with a property or wildcard in its path, or whose target is not among
    /// <paramref name="filesRead"/>. An <c>Import</c> with an <c>Sdk</c> attribute is the SDK
    /// check's. <c>$(MSBuildThisFileDirectory)</c> is the importing file's folder.
    /// </summary>
    private static List<string> ImportViolations(string relativePath, XDocument file, IEnumerable<string> filesRead)
    {
        const string ThisFileDirectory = "$(MSBuildThisFileDirectory)";
        var read = filesRead.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var folder = Path.GetDirectoryName(relativePath) ?? string.Empty;
        var violations = new List<string>();

        foreach (var import in file.Descendants().Where(element => IsNamed(element.Name, "Import")))
        {
            var project = AttributeValue(import, "Project");

            if (project is null || AttributeValue(import, "Sdk") is not null)
            {
                continue;
            }

            var target = project.Replace('\\', '/');

            if (target.StartsWith(ThisFileDirectory, StringComparison.OrdinalIgnoreCase))
            {
                target = target[ThisFileDirectory.Length..];
            }

            if (target.Contains("$(") || target.Contains('*') || !read.Contains(Resolve(folder, target)))
            {
                violations.Add($"{relativePath} imports {project}, a file that is not read.");
            }
        }

        return violations;
    }

    /// <summary>Returns the target of an import, relative to the repository root, with forward slashes.</summary>
    private static string Resolve(string folder, string target)
    {
        var anchor = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "import-root"));
        var full = Path.GetFullPath(Path.Combine(anchor, folder, target));

        return Path.GetRelativePath(anchor, full).Replace('\\', '/');
    }

    private static bool IsAllowedReference(string projectName, XElement item, string packageName) =>
        IsPackageReference(item)
            && projectName.EndsWith(".UnitTests", StringComparison.Ordinal)
            && IsOnlyPackage(packageName);

    private static bool IsPackageReference(XElement item) => IsNamed(item.Name, PackageReference);

    private static bool IsOnlyPackage(string packageName) =>
        packageName.Equals(OnlyPackage, StringComparison.OrdinalIgnoreCase);

    /// <summary>Returns the document's MSBuild items of one kind, with or without the MSBuild XML namespace.</summary>
    private static IEnumerable<XElement> Items(XDocument document, string kind) =>
        document.Descendants()
            .Where(element => IsNamed(element.Name, kind)
                && element.Parent is { } parent && IsNamed(parent.Name, "ItemGroup"));

    /// <summary>
    /// Returns the package names the items include or update. One item may list several; an item
    /// that only removes names none.
    /// </summary>
    private static List<string> PackageNames(IEnumerable<XElement> items) =>
        items
            .Select(item => AttributeValue(item, "Include") ?? AttributeValue(item, "Update") ?? string.Empty)
            .SelectMany(SplitList)
            .ToList();

    /// <summary>Says whether the item carries the metadata, as an attribute or a child element.</summary>
    private static bool HasMetadata(XElement item, string name) =>
        AttributeValue(item, name) is not null || item.Elements().Any(child => IsNamed(child.Name, name));

    /// <summary>Says whether the XML name is the MSBuild name, ignoring case and XML namespace.</summary>
    private static bool IsNamed(XName name, string msBuildName) =>
        name.LocalName.Equals(msBuildName, StringComparison.OrdinalIgnoreCase);

    private static string? AttributeValue(XElement element, string name) =>
        element.Attributes().FirstOrDefault(attribute => IsNamed(attribute.Name, name))?.Value;

    /// <summary>Splits an MSBuild list, whose entries are separated by semicolons.</summary>
    private static string[] SplitList(string list) =>
        list.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>
    /// Returns every project to check: those <c>Surl.slnx</c> lists, and any <c>.csproj</c> in
    /// the project folders it does not list.
    /// </summary>
    private static List<string> Projects(string root) =>
        SolutionProjects(root).Union(FilesInProjectFolders(root, ".csproj")).ToList();

    /// <summary>
    /// Returns the path of every project <c>Surl.slnx</c> lists, relative to the root, with
    /// forward slashes.
    /// </summary>
    private static List<string> SolutionProjects(string root) =>
        XDocument.Load(Path.Combine(root, "Surl.slnx"))
            .Descendants("Project")
            .Select(project => ((string)project.Attribute("Path")!).Replace('\\', '/'))
            .ToList();

    /// <summary>
    /// Returns the path of every C# file-based app: at the root, where a stray one would still be
    /// checked, and in <see cref="FileBasedAppsFolder"/>.
    /// </summary>
    private static IEnumerable<string> FileBasedApps(string root) =>
        Directory.EnumerateFiles(root, "*.cs")
            .Concat(Directory.EnumerateFiles(Path.Combine(root, FileBasedAppsFolder), "*.cs"));

    private static List<string> SharedMsBuildFiles(string root) =>
        FilesInProjectFolders(root, ".props", ".targets");

    /// <summary>
    /// Returns every file with one of the extensions at the root, under the top-level folders that
    /// hold the solution's C# projects and under <see cref="FileBasedAppsFolder"/>, outside build
    /// output: relative to the root, with forward slashes.
    /// </summary>
    private static List<string> FilesInProjectFolders(string root, params string[] extensions)
    {
        var projectFolders = SolutionProjects(root)
            .Where(path => path.EndsWith(".csproj", StringComparison.Ordinal))
            .Select(path => path.Split('/')[0])
            .Append(FileBasedAppsFolder)
            .Distinct();

        return Directory.EnumerateFiles(root)
            .Concat(projectFolders.SelectMany(folder =>
                Directory.EnumerateFiles(Path.Combine(root, folder), "*", SearchOption.AllDirectories)))
            .Where(path => extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
                && !ProtocolIsolationTests.IsUnderBuildOutput(root, path))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(path => !path.StartsWith(AotConsumerFolder, StringComparison.Ordinal))
            .ToList();
    }

    private static XDocument ImportDocument(string import) =>
        XDocument.Parse($"<Project>{import}</Project>");

    private static XDocument ItemsDocument(string items) =>
        XDocument.Parse($"<Project><ItemGroup>{items}</ItemGroup></Project>");
}

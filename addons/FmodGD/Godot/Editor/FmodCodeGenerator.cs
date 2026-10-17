#if TOOLS
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Godot;

// ReSharper disable once CheckNamespace
namespace Addons.FmodGD.Editor;

/// <summary>
///     Result metadata returned by code generation operations.
/// </summary>
public record FmodCodeGenerationResult(
    bool Success,
    string Message,
    int EventCount,
    int SnapshotCount,
    int BankCount,
    int BusCount,
    int VcaCount,
    int ParameterCount,
    int EnumCount,
    string FilePath
);

/// <summary>
///     Responsible for generating strongly-typed C# constants and enums
///     for FMOD Studio assets (events with dual path/ref, snapshots, banks, buses, VCAs, parameters).
/// </summary>
public static class FmodCodeGenerator
{
    private const string DefaultConstantsPath = "res://addons/FmodGD/FmodConstants.g.cs";
    private const string DefaultNamespace = "Addons.FmodGD";

    private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
        "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
        "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
        "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
        "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
        "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this",
        "throw", "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort",
        "using", "virtual", "void", "volatile", "while"
    };

    /// <summary>
    ///     Reads all loaded FMOD project assets via FmodProjectService and writes
    ///     strongly-typed C# code to the target constants file.
    /// </summary>
    public static FmodCodeGenerationResult GenerateConstantsFile(string? targetResPath = null)
    {
        targetResPath ??= DefaultConstantsPath;

        if (FmodServer.Instance == null || !FmodServer.Instance.IsInitialized)
            return new FmodCodeGenerationResult(
                false,
                "FMOD Server is not initialized. Please ensure banks are loaded.",
                0, 0, 0, 0, 0, 0, 0,
                targetResPath
            );

        try
        {
            var allEvents = FmodProjectService.GetAllEvents();
            var bankHierarchy = FmodProjectService.GetBankHierarchy();
            var buses = FmodProjectService.GetAllBuses();
            var vcas = FmodProjectService.GetAllVcas();
            var parameters = FmodProjectService.GetAllProjectParameters();

            var eventItems = new List<(string Path, string Guid)>();
            var snapshotItems = new List<(string Path, string Guid)>();
            foreach (var ev in allEvents)
            {
                if (string.IsNullOrEmpty(ev.Path)) continue;
                var item = (ev.Path, ev.Guid.ToFormattedString());
                if (ev.Path.StartsWith("snapshot:/", StringComparison.OrdinalIgnoreCase))
                    snapshotItems.Add(item);
                else
                    eventItems.Add(item);
            }

            // Extract banks with paths and GUIDs
            var bankItems = new List<(string Name, string Path, string Guid)>();
            var seenBankPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var bank in bankHierarchy)
                if (!string.IsNullOrEmpty(bank.Path) && seenBankPaths.Add(bank.Path))
                    bankItems.Add((bank.BankName, bank.Path, bank.Guid.ToFormattedString()));

            var code = GenerateSourceCode(
                eventItems,
                snapshotItems,
                bankItems,
                buses,
                vcas,
                parameters
            );

            var globalPath = ProjectSettings.GlobalizePath(targetResPath);
            var dir = Path.GetDirectoryName(globalPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);

            File.WriteAllText(globalPath, code, Encoding.UTF8);

            if (Engine.IsEditorHint())
                try
                {
                    EditorInterface.Singleton?.GetResourceFilesystem()?.Scan();
                }
                catch
                {
                    // Can happen in headless test environments without full editor GUI
                }

            var enumCount = parameters.Count(p => p is { IsLabeled: true, Labels.Count: > 0 });

            var summary =
                $"Generated C# constants: {eventItems.Count} events (dual path/ref), {snapshotItems.Count} snapshots, " +
                $"{bankItems.Count} banks, {buses.Count} buses, {vcas.Count} VCAs, " +
                $"{parameters.Count} parameters, {enumCount} labeled enums at {targetResPath}";

            return new FmodCodeGenerationResult(
                true,
                summary,
                eventItems.Count,
                snapshotItems.Count,
                bankItems.Count,
                buses.Count,
                vcas.Count,
                parameters.Count,
                enumCount,
                targetResPath
            );
        }
        catch (Exception ex)
        {
            return new FmodCodeGenerationResult(
                false,
                $"Failed to generate constants: {ex.Message}",
                0, 0, 0, 0, 0, 0, 0,
                targetResPath
            );
        }
    }

    /// <summary>
    ///     Pure code generator that transforms asset lists into strongly-typed C# syntax.
    ///     Can be tested in isolation without active FMOD server runtime.
    /// </summary>
    public static string GenerateSourceCode(
        IEnumerable<(string Path, string Guid)> events,
        IEnumerable<(string Path, string Guid)> snapshots,
        IEnumerable<(string Name, string Path, string Guid)> banks,
        IEnumerable<string> buses,
        IEnumerable<string> vcas,
        IEnumerable<FmodParameterMetadata> parameters,
        string namespaceName = DefaultNamespace)
    {
        var sb = new StringBuilder();
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("// Generated by FmodGD for a strongly-typed alternative to bank and event names.");
        sb.AppendLine("// Do not modify this file manually. Update through the event explorer.");
        sb.AppendLine();
        sb.AppendLine($"namespace {namespaceName};");
        sb.AppendLine();

        GenerateEventTreeClass(sb, "FmodEvents", "event:/", events);

        GenerateEventTreeClass(sb, "FmodSnapshots", "snapshot:/", snapshots);

        GenerateBanksClass(sb, banks);

        GenerateBusesClass(sb, buses);

        GenerateVcasClass(sb, vcas);
 
        var paramList = parameters as IReadOnlyList<FmodParameterMetadata> ?? parameters.ToList();

        GenerateParametersClass(sb, paramList); // parameters

        GenerateParameterEnums(sb, paramList); // labeled parameter enums

        return sb.ToString();
    }

    #region Event & Snapshot Hierarchical Tree Generation

    private class EventTreeNode
    {
        public string Name { get; init; } = "";
        public Dictionary<string, EventTreeNode> Children { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<(string Name, string Path, string Guid)> Leaves { get; } = new();
    }

    private static void GenerateEventTreeClass(
        StringBuilder sb,
        string rootClassName,
        string prefixToTrim,
        IEnumerable<(string Path, string Guid)> items)
    {
        var root = new EventTreeNode { Name = rootClassName };

        foreach (var (path, guid) in items)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;

            var cleanPath = path;
            if (cleanPath.StartsWith(prefixToTrim, StringComparison.OrdinalIgnoreCase))
                cleanPath = cleanPath[prefixToTrim.Length..];
            cleanPath = cleanPath.Trim('/');

            var parts = cleanPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;

            var current = root;
            for (var i = 0; i < parts.Length - 1; i++)
            {
                var folderName = SanitizeIdentifier(parts[i]);
                if (!current.Children.TryGetValue(folderName, out var child))
                {
                    child = new EventTreeNode { Name = folderName };
                    current.Children[folderName] = child;
                }

                current = child;
            }

            var leafName = SanitizeIdentifier(parts[^1]);
            current.Leaves.Add((leafName, path, guid));
        }

        WriteEventNode(sb, root, 0);
        sb.AppendLine();
    }

    private static void WriteEventNode(StringBuilder sb, EventTreeNode node, int indentLevel)
    {
        var indent = new string(' ', indentLevel * 4);
        sb.AppendLine($"{indent}public static class {node.Name}");
        sb.AppendLine($"{indent}{{");

        var innerIndent = new string(' ', (indentLevel + 1) * 4);
        var childFolderNames = new HashSet<string>(node.Children.Keys, StringComparer.OrdinalIgnoreCase);
        var seenLeafNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (leafName, path, guid) in node.Leaves)
        {
            var baseName = childFolderNames.Contains(leafName) ? leafName + "Event" : leafName;
            var uniqueLeafName = EnsureUnique(baseName, seenLeafNames);

            sb.AppendLine($"{innerIndent}public const string {uniqueLeafName} = \"{EscapeString(path)}\";");
            sb.AppendLine(
                $"{innerIndent}public static readonly FmodEventReference {uniqueLeafName}Ref = new(\"{EscapeString(path)}\", \"{EscapeString(guid)}\");");
            sb.AppendLine();
        }

        foreach (var child in node.Children.Values.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
            WriteEventNode(sb, child, indentLevel + 1);

        sb.AppendLine($"{indent}}}");
    }

    #endregion

    #region Banks, Buses, VCAs, Parameters

    private static void GenerateBanksClass(StringBuilder sb, IEnumerable<(string Name, string Path, string Guid)> banks)
    {
        sb.AppendLine("public static class FmodBanks");
        sb.AppendLine("{");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, path, guid) in banks.OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(path)) continue;

            var cleanName = !string.IsNullOrEmpty(name) ? name : Path.GetFileNameWithoutExtension(path);
            var identifier = EnsureUnique(SanitizeIdentifier(cleanName), seen);

            sb.AppendLine($"    public const string {identifier} = \"{EscapeString(path)}\";");
            if (!string.IsNullOrEmpty(guid))
                sb.AppendLine($"    public const string {identifier}Guid = \"{EscapeString(guid)}\";");
            sb.AppendLine();
        }

        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void GenerateBusesClass(StringBuilder sb, IEnumerable<string> buses)
    {
        GeneratePathConstantsClass(sb, "FmodBuses", "bus:/", buses, "Master");
    }

    private static void GenerateVcasClass(StringBuilder sb, IEnumerable<string> vcas)
    {
        GeneratePathConstantsClass(sb, "FmodVcas", "vca:/", vcas);
    }

    private static void GeneratePathConstantsClass(
        StringBuilder sb,
        string className,
        string prefix,
        IEnumerable<string> paths,
        string? rootName = null)
    {
        sb.AppendLine($"public static class {className}");
        sb.AppendLine("{");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(path)) continue;

            string identifier;
            if (rootName != null && (path == prefix || path == prefix.TrimEnd('/')))
            {
                identifier = rootName;
            }
            else
            {
                var clean = path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? path[prefix.Length..] : path;
                identifier = SanitizeIdentifier(clean);
                if (string.IsNullOrEmpty(identifier))
                    identifier = "Item";
            }

            identifier = EnsureUnique(identifier, seen);
            sb.AppendLine($"    public const string {identifier} = \"{EscapeString(path)}\";");
        }

        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void GenerateParametersClass(StringBuilder sb, IEnumerable<FmodParameterMetadata> parameters)
    {
        sb.AppendLine("public static class FmodParameters");
        sb.AppendLine("{");

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var param in parameters.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(param.Name)) continue;

            var identifier = EnsureUnique(SanitizeIdentifier(param.Name), seen);
            sb.AppendLine($"    public const string {identifier} = \"{EscapeString(param.Name)}\";");
        }

        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static void GenerateParameterEnums(StringBuilder sb, IEnumerable<FmodParameterMetadata> parameters)
    {
        var labeledParams = parameters
            .Where(p => p is { IsLabeled: true, Labels.Count: > 0 })
            .GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (labeledParams.Count == 0) return;

        sb.AppendLine("public static class FmodEnums");
        sb.AppendLine("{");

        var seenEnums = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var param in labeledParams)
        {
            var enumName = EnsureUnique(SanitizeIdentifier(param.Name), seenEnums);

            sb.AppendLine($"    public enum {enumName} : int");
            sb.AppendLine("    {");

            var seenMembers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var idx = 0; idx < param.Labels.Count; idx++)
            {
                var rawName = SanitizeIdentifier(param.Labels[idx]);
                var memberName = EnsureUnique(string.IsNullOrEmpty(rawName) ? $"Value{idx}" : rawName, seenMembers);
                sb.AppendLine($"        {memberName} = {idx},");
            }

            sb.AppendLine("    }");
            sb.AppendLine();
        }

        sb.AppendLine("}");
        sb.AppendLine();
    }

    private static string EnsureUnique(string name, HashSet<string> seen)
    {
        var unique = name;
        var counter = 2;
        while (!seen.Add(unique)) unique = $"{name}_{counter++}";
        return unique;
    }

    #endregion

    #region Identifier Sanitization & String Escaping

    /// <summary>
    ///     Sanitizes an arbitrary name or path segment into a valid, idiomatic PascalCase C# identifier.
    ///     Handles spaces, slashes, punctuation, leading digits, and C# reserved keywords.
    /// </summary>
    public static string SanitizeIdentifier(string rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
            return "Unknown";

        var clean = rawName;
        if (clean.Contains(":/"))
            clean = clean[(clean.IndexOf(":/", StringComparison.Ordinal) + 2)..];
        clean = clean.Trim('/');

        var parts = clean.Split(
        [
            '/', ' ', '-', '_', '.', ':', '(', ')', '[', ']', '{', '}', '+', '=', '!', '@', '#', '$', '%', '^', '&',
                '*', ',', ';', '\'', '"', '\\', '|', '<', '>', '?'
        ], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return "Unknown";

        var sb = new StringBuilder();
        foreach (var part in parts)
        {
            if (string.IsNullOrEmpty(part)) continue;
            var capitalized = char.ToUpperInvariant(part[0]) + (part.Length > 1 ? part[1..] : "");
            sb.Append(capitalized);
        }

        var result = sb.ToString();
        if (string.IsNullOrEmpty(result))
            return "Unknown";

        if (char.IsDigit(result[0]))
            result = "_" + result;

        if (CSharpKeywords.Contains(result))
            result = "@" + result;

        return result;
    }

    private static string EscapeString(string text)
    {
        return string.IsNullOrEmpty(text) 
            ? "" 
            : text.Replace("\\", @"\\").Replace("\"", "\\\"");
    }

    #endregion
}
#endif
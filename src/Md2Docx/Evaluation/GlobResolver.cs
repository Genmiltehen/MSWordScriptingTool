using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>
/// Разрешает GLOB в массив относительных путей. Используется value-директивой
/// @GLOB и как источник списка для @FOREACH.
/// </summary>
public static class GlobResolver
{
    public static ArrayValue Resolve(BuilderContext context, DataValue argument)
    {
        string? pattern = null;
        string? directory = null;
        var recursive = false;

        if (argument is StringValue patternValue)
        {
            pattern = patternValue.Value;
        }
        else if (argument is ObjectValue obj)
        {
            pattern = BuiltinActions.AsString(
                obj.Properties.TryGetValue("pattern", out var value)
                    ? value
                    : new StringValue(string.Empty));
            directory = BuiltinActions.AsString(
                obj.Properties.TryGetValue("dir", out var dir) ? dir : new StringValue(string.Empty));
            recursive = ReadBool(obj, "recursive", context);

            foreach (var key in obj.Properties.Keys)
            {
                if (key is not ("pattern" or "dir" or "recursive"))
                {
                    context.Diagnostics.Warning(
                        $"GLOB: неизвестное поле «{key}».",
                        context.CurrentPosition,
                        null,
                        context.CurrentLength,
                        "docsrc.glob-field");
                }
            }
        }

        if (string.IsNullOrWhiteSpace(pattern))
        {
            context.Diagnostics.Warning(
                "GLOB ожидает непустой pattern.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.glob-pattern");
            return new ArrayValue([]);
        }

        try
        {
            var baseDirectory = string.IsNullOrWhiteSpace(directory)
                ? context.CurrentSourceDirectory
                : context.ResolvePath(directory);
            if (!Directory.Exists(baseDirectory))
            {
                context.Diagnostics.Warning(
                    $"GLOB: каталог не найден: {baseDirectory}",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.glob-dir");
                return new ArrayValue([]);
            }

            var files = Directory.GetFiles(
                    baseDirectory,
                    pattern,
                    recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(path => Path.GetRelativePath(context.CurrentSourceDirectory, path).Replace('\\', '/'))
                .Select(path => (DataValue)new StringValue(path))
                .ToList();

            return new ArrayValue(files);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            context.Diagnostics.Warning(
                $"GLOB: {ex.Message}",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.glob-error");
            return new ArrayValue([]);
        }
    }

    private static bool ReadBool(ObjectValue obj, string key, BuilderContext context)
    {
        if (!obj.Properties.TryGetValue(key, out var value))
        {
            return false;
        }

        var raw = BuiltinActions.AsString(value).Trim().ToLowerInvariant();
        if (raw is "true" or "1" or "on" or "yes") return true;
        if (raw is "false" or "0" or "off" or "no") return false;

        context.Diagnostics.Warning(
            $"GLOB: «{key}» ожидает true/false.",
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.glob-option");
        return false;
    }
}

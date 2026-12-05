using Md2Docx.Evaluation;
using Md2Docx.Language;

namespace Md2Docx.Configuration;

/// <summary>Директивы работы с путями. Возвращают PathValue.</summary>
public static partial class DefaultConfig
{
    [Directive("PATH_ABSOLUTE", "\"string|path\"")]
    public static void PathAbsolute(BuilderContext context, DataValue argument) =>
        RenderPathValue(context, PathAbsoluteValue(context, argument));

    [DirectiveValue("PATH_ABSOLUTE", "\"string|path\"")]
    public static DataValue? PathAbsoluteValue(BuilderContext context, DataValue argument)
    {
        var path = ReadPathValue(context, argument, "PATH_ABSOLUTE");
        return path is null ? null : new PathValue(ToAbsolutePath(context, path));
    }

    [Directive("PATH_RELATIVE", "\"string|path\"")]
    public static void PathRelative(BuilderContext context, DataValue argument) =>
        RenderPathValue(context, PathRelativeValue(context, argument));

    [DirectiveValue("PATH_RELATIVE", "\"string|path\"")]
    public static DataValue? PathRelativeValue(BuilderContext context, DataValue argument)
    {
        var path = ReadPathValue(context, argument, "PATH_RELATIVE");
        return path is null ? null : new PathValue(ToRelativePath(context, path));
    }

    [Directive("PATH_RELATIVE_TO", /*lang=json*/ """{"path": "string|path", "base": "string|path"}""")]
    public static void PathRelativeTo(BuilderContext context, DataValue argument) =>
        RenderPathValue(context, PathRelativeToValue(context, argument));

    [DirectiveValue("PATH_RELATIVE_TO", /*lang=json*/ """{"path": "string|path", "base": "string|path"}""")]
    public static DataValue? PathRelativeToValue(BuilderContext context, DataValue argument)
    {
        if (argument is not ObjectValue obj)
        {
            context.Diagnostics.Warning(
                "PATH_RELATIVE_TO ожидает объект { path, base }.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.path-argument");
            return null;
        }

        foreach (var key in obj.Properties.Keys)
        {
            if (key is not ("path" or "base"))
            {
                context.Diagnostics.Warning(
                    $"PATH_RELATIVE_TO: неизвестное поле «{key}».",
                    context.CurrentPosition,
                    null,
                    context.CurrentLength,
                    "docsrc.path-field");
            }
        }

        if (!obj.Properties.TryGetValue("path", out var pathValue)
            || !obj.Properties.TryGetValue("base", out var baseValue))
        {
            context.Diagnostics.Warning(
                "PATH_RELATIVE_TO: поля path и base обязательны.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.path-field");
            return null;
        }

        var path = ReadPathValue(context, pathValue, "PATH_RELATIVE_TO.path");
        var basePath = ReadPathValue(context, baseValue, "PATH_RELATIVE_TO.base");
        if (path is null || basePath is null)
        {
            return null;
        }

        var absolutePath = ToAbsolutePath(context, path);
        var absoluteBase = ToAbsolutePath(context, basePath);
        var relative = Path.GetRelativePath(absoluteBase, absolutePath).Replace('\\', '/');
        return new PathValue(relative);
    }

    [Directive("PATH_MAKE", /*lang=json*/ """["string|path", "..."]""")]
    [Directive("PATH_JOIN", /*lang=json*/ """["string|path", "..."]""")]
    public static void PathMake(BuilderContext context, DataValue argument) =>
        RenderPathValue(context, PathMakeValue(context, argument));

    [DirectiveValue("PATH_MAKE", /*lang=json*/ """["string|path", "..."]""")]
    [DirectiveValue("PATH_JOIN", /*lang=json*/ """["string|path", "..."]""")]
    public static DataValue? PathMakeValue(BuilderContext context, DataValue argument)
    {
        if (argument is not ArrayValue array || array.Items.Count == 0)
        {
            context.Diagnostics.Warning(
                "PATH_MAKE ожидает непустой массив частей пути.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.path-make");
            return null;
        }

        string? combined = null;
        foreach (var item in array.Items)
        {
            var part = BuiltinActions.AsString(item).Trim();
            if (part.Length == 0)
            {
                continue;
            }

            combined = combined is null
                ? part
                : Path.IsPathRooted(part)
                    ? part
                    : Path.Combine(combined, part);
        }

        if (string.IsNullOrWhiteSpace(combined))
        {
            context.Diagnostics.Warning(
                "PATH_MAKE: все части пути пусты.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.path-make");
            return null;
        }

        return new PathValue(ToAbsolutePath(context, combined));
    }

    [Directive("PATH_DIR", "\"string|path\"")]
    [Directive("PATH_PARENT", "\"string|path\"")]
    public static void PathDirectory(BuilderContext context, DataValue argument) =>
        RenderPathValue(context, PathDirectoryValue(context, argument));

    [DirectiveValue("PATH_DIR", "\"string|path\"")]
    [DirectiveValue("PATH_PARENT", "\"string|path\"")]
    public static DataValue? PathDirectoryValue(BuilderContext context, DataValue argument)
    {
        var path = ReadPathValue(context, argument, "PATH_DIR");
        if (path is null)
        {
            return null;
        }

        var absolute = ToAbsolutePath(context, path);
        var directory = Path.GetDirectoryName(absolute);
        if (directory is null)
        {
            context.Diagnostics.Warning(
                $"PATH_DIR: у пути «{path}» нет родительского каталога.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.path-parent");
            return null;
        }

        return new PathValue(directory.Replace('\\', '/'));
    }

    [Directive("PATH_FILENAME", "\"string|path\"")]
    public static void PathFileName(BuilderContext context, DataValue argument) =>
        RenderPathValue(context, PathFileNameValue(context, argument));

    [DirectiveValue("PATH_FILENAME", "\"string|path\"")]
    public static DataValue? PathFileNameValue(BuilderContext context, DataValue argument)
    {
        var path = ReadPathValue(context, argument, "PATH_FILENAME");
        return path is null
            ? null
            : new StringValue(Path.GetFileName(ToAbsolutePath(context, path)));
    }

    [Directive("PATH_STEM", "\"string|path\"")]
    public static void PathStem(BuilderContext context, DataValue argument) =>
        RenderPathValue(context, PathStemValue(context, argument));

    [DirectiveValue("PATH_STEM", "\"string|path\"")]
    public static DataValue? PathStemValue(BuilderContext context, DataValue argument)
    {
        var path = ReadPathValue(context, argument, "PATH_STEM");
        return path is null
            ? null
            : new StringValue(Path.GetFileNameWithoutExtension(ToAbsolutePath(context, path)));
    }

    [Directive("PATH_EXTENSION", "\"string|path\"")]
    public static void PathExtension(BuilderContext context, DataValue argument) =>
        RenderPathValue(context, PathExtensionValue(context, argument));

    [DirectiveValue("PATH_EXTENSION", "\"string|path\"")]
    public static DataValue? PathExtensionValue(BuilderContext context, DataValue argument)
    {
        var path = ReadPathValue(context, argument, "PATH_EXTENSION");
        return path is null
            ? null
            : new StringValue(Path.GetExtension(ToAbsolutePath(context, path)));
    }

    [Directive("PATH_NORMALIZE", "\"string|path\"")]
    public static void PathNormalize(BuilderContext context, DataValue argument) =>
        RenderPathValue(context, PathNormalizeValue(context, argument));

    [DirectiveValue("PATH_NORMALIZE", "\"string|path\"")]
    public static DataValue? PathNormalizeValue(BuilderContext context, DataValue argument)
    {
        var path = ReadPathValue(context, argument, "PATH_NORMALIZE");
        return path is null ? null : new PathValue(ToAbsolutePath(context, path));
    }

    [Directive("PATH_EXISTS", "\"string|path\"")]
    public static void PathExists(BuilderContext context, DataValue argument) =>
        RenderPathValue(context, PathExistsValue(context, argument));

    [DirectiveValue("PATH_EXISTS", "\"string|path\"")]
    public static DataValue? PathExistsValue(BuilderContext context, DataValue argument)
    {
        var path = ReadPathValue(context, argument, "PATH_EXISTS");
        if (path is null)
        {
            return null;
        }

        var absolute = ToAbsolutePath(context, path);
        var exists = File.Exists(absolute) || Directory.Exists(absolute);
        return new StringValue(exists ? "true" : "false");
    }

    [Directive("PATH_IS_ABSOLUTE", "\"string|path\"")]
    public static void PathIsAbsolute(BuilderContext context, DataValue argument) =>
        RenderPathValue(context, PathIsAbsoluteValue(context, argument));

    [DirectiveValue("PATH_IS_ABSOLUTE", "\"string|path\"")]
    public static DataValue? PathIsAbsoluteValue(BuilderContext context, DataValue argument)
    {
        var path = ReadPathValue(context, argument, "PATH_IS_ABSOLUTE");
        return path is null
            ? null
            : new StringValue(Path.IsPathRooted(path) ? "true" : "false");
    }

    private static void RenderPathValue(BuilderContext context, DataValue? value)
    {
        if (value is not null)
        {
            Text(context, value);
        }
    }

    private static string? ReadPathValue(
        BuilderContext context,
        DataValue value,
        string directive)
    {
        if (value is StringValue path && !string.IsNullOrWhiteSpace(path.Value))
        {
            return path.Value;
        }

        context.Diagnostics.Warning(
            $"{directive}: ожидает непустой путь (string или path).",
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.path-argument");
        return null;
    }

    /// <summary>Абсолютный путь относительно текущего .docsrc; всегда с «/».</summary>
    private static string ToAbsolutePath(BuilderContext context, string path)
    {
        var combined = Path.IsPathRooted(path)
            ? path
            : Path.Combine(context.CurrentSourceDirectory, path);
        return Path.GetFullPath(combined).Replace('\\', '/');
    }

    /// <summary>Путь относительно текущего .docsrc; всегда с «/».</summary>
    private static string ToRelativePath(BuilderContext context, string path)
    {
        var absolute = ToAbsolutePath(context, path);
        var baseDirectory = Path.GetFullPath(context.CurrentSourceDirectory);
        var relative = Path.GetRelativePath(baseDirectory, absolute);
        return relative.Replace('\\', '/');
    }
}

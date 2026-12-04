using System.Text;
using System.Text.RegularExpressions;
using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>
/// Собирает библиографическое описание по ГОСТ 7.1–2003 из структурированных
/// полей @SOURCE. Точный режим — поле text: оно возвращается без переформатирования.
/// </summary>
public static class SourceFormatter
{
    private static readonly Regex Whitespace = new(@"\s+", RegexOptions.CultureInvariant);

    public static string? Build(ObjectValue source, BuilderContext context)
    {
        foreach (var key in source.Properties.Keys)
        {
            if (key is not ("id" or "text" or "type" or "authors" or "title" or "subtitle"
                or "edition" or "place" or "publisher" or "year" or "pages" or "volume"
                or "part" or "journal" or "issue" or "url" or "accessed" or "editors"
                or "compilers" or "organization" or "designation" or "effective"))
            {
                Warn(context, $"SOURCE: неизвестное поле «{key}».");
            }
        }

        if (ReadString(source, "text") is { Length: > 0 } exact)
        {
            return EnsurePeriod(Normalize(exact));
        }

        var title = ReadString(source, "title");
        if (string.IsNullOrWhiteSpace(title))
        {
            Warn(context, "SOURCE: нужно поле text или title.");
            return null;
        }

        var type = ReadString(source, "type").ToLowerInvariant();
        if (type.Length == 0)
        {
            type = source.Properties.ContainsKey("journal")
                ? "article"
                : source.Properties.ContainsKey("url")
                    ? "web"
                    : "book";
        }

        return type switch
        {
            "article" => BuildArticle(source, title, context),
            "web" => BuildWeb(source, title),
            "standard" => BuildStandard(source, title),
            "book" or "collection" or "conference" or "methodical" => BuildBook(source, title),
            "law" => WarnAndNull(context,
                "SOURCE: для законов и нормативных актов используйте режим text."),
            _ => WarnAndNull(context, $"SOURCE: неизвестный тип источника «{type}».")
        };
    }

    private static string BuildBook(ObjectValue source, string title)
    {
        var authors = ReadAuthors(source);
        var subtitle = ReadString(source, "subtitle").TrimEnd('.');
        title = title.TrimEnd('.');
        var builder = new StringBuilder();

        if (authors.Count is > 0 and <= 3)
        {
            builder.Append(authors[0].Canonical).Append(' ');
        }

        builder.Append(title);
        if (subtitle.Length > 0)
        {
            builder.Append(" : ").Append(subtitle);
        }

        if (authors.Count is > 0 and <= 3)
        {
            builder.Append(" / ")
                .AppendJoin(", ", authors.Select(author => author.Display));
        }
        else if (authors.Count > 3)
        {
            builder.Append(" / ")
                .Append(authors[0].Display)
                .Append(" [и др.]");
        }
        else if (ReadString(source, "organization") is { Length: > 0 } organization)
        {
            builder.Append(" / ").Append(organization.TrimEnd('.'));
        }

        if (ReadString(source, "editors") is { Length: > 0 } editors)
        {
            builder.Append(" ; под ред. ").Append(editors.TrimEnd('.'));
        }

        if (ReadString(source, "compilers") is { Length: > 0 } compilers)
        {
            builder.Append(" ; сост.: ").Append(compilers.TrimEnd('.'));
        }

        if (ReadString(source, "edition") is { Length: > 0 } edition)
        {
            builder.Append(". – ").Append(edition.TrimEnd('.'));
        }

        AppendOutputData(
            builder,
            ReadString(source, "place"),
            ReadString(source, "publisher"),
            ReadString(source, "year"));

        if (ReadString(source, "volume") is { Length: > 0 } volume)
        {
            builder.Append(". – ").Append(volume.TrimEnd('.'));
        }

        if (ReadString(source, "part") is { Length: > 0 } part)
        {
            builder.Append(". – ").Append(part.TrimEnd('.'));
        }

        AppendPages(builder, ReadString(source, "pages"));
        return EnsurePeriod(builder.ToString());
    }

    private static string BuildArticle(ObjectValue source, string title, BuilderContext context)
    {
        var authors = ReadAuthors(source);
        var journal = ReadString(source, "journal").TrimEnd('.');
        if (journal.Length == 0)
        {
            Warn(context, "SOURCE: для статьи нужно поле journal.");
            return title;
        }

        title = title.TrimEnd('.');
        var builder = new StringBuilder();
        if (authors.Count is > 0 and <= 3)
        {
            builder.Append(authors[0].Canonical).Append(' ').Append(title);
            builder.Append(" / ").AppendJoin(", ", authors.Select(author => author.Display));
        }
        else
        {
            builder.Append(title);
            if (authors.Count > 3)
            {
                builder.Append(" / ").Append(authors[0].Display).Append(" [и др.]");
            }
        }

        builder.Append(" // ").Append(journal);
        if (ReadString(source, "year") is { Length: > 0 } year)
        {
            builder.Append(". – ").Append(year.TrimEnd('.'));
        }
        if (ReadString(source, "issue") is { Length: > 0 } issue)
        {
            builder.Append(". – № ").Append(issue);
        }
        if (ReadString(source, "pages") is { Length: > 0 } pages)
        {
            builder.Append(". – С. ").Append(pages);
        }

        return EnsurePeriod(builder.ToString());
    }

    private static string BuildWeb(ObjectValue source, string title)
    {
        title = title.TrimEnd('.');
        var builder = new StringBuilder(title);

        if (ReadString(source, "organization") is { Length: > 0 } organization)
        {
            builder.Append(" / ").Append(organization.TrimEnd('.'));
        }

        var place = ReadString(source, "place");
        var year = ReadString(source, "year").TrimEnd('.');
        if (place.Length > 0 || year.Length > 0)
        {
            builder.Append(". – ");
            if (place.Length > 0) builder.Append(place);
            if (place.Length > 0 && year.Length > 0) builder.Append(", ");
            if (year.Length > 0) builder.Append(year);
        }

        if (ReadString(source, "url") is { Length: > 0 } url)
        {
            builder.Append(". – Режим доступа: ").Append(url);
        }

        if (ReadString(source, "accessed") is { Length: > 0 } accessed)
        {
            builder.Append(". – Дата доступа: ").Append(accessed);
        }

        return EnsurePeriod(builder.ToString());
    }

    private static string BuildStandard(ObjectValue source, string title)
    {
        title = title.TrimEnd('.');
        var builder = new StringBuilder(title);
        if (ReadString(source, "designation") is { Length: > 0 } designation)
        {
            builder.Append(" : ").Append(designation);
        }
        if (ReadString(source, "effective") is { Length: > 0 } effective)
        {
            builder.Append(". – Введ. ").Append(effective);
        }

        AppendOutputData(
            builder,
            ReadString(source, "place"),
            ReadString(source, "publisher"),
            ReadString(source, "year"));
        AppendPages(builder, ReadString(source, "pages"));
        return EnsurePeriod(builder.ToString());
    }

    private static void AppendOutputData(
        StringBuilder builder,
        string place,
        string publisher,
        string year)
    {
        if (place.Length == 0 && publisher.Length == 0 && year.Length == 0)
        {
            return;
        }

        builder.Append(". – ");
        if (place.Length > 0) builder.Append(place);
        if (publisher.Length > 0)
        {
            if (place.Length > 0) builder.Append(" : ");
            builder.Append(publisher.TrimEnd('.'));
        }
        if (year.Length > 0)
        {
            if (place.Length > 0 || publisher.Length > 0) builder.Append(", ");
            builder.Append(year.TrimEnd('.'));
        }
    }

    private static void AppendPages(StringBuilder builder, string pages)
    {
        if (pages.Length == 0)
        {
            return;
        }

        var value = pages.TrimEnd('.');
        builder.Append(". – ").Append(value);
        if (value.EndsWith("с", StringComparison.OrdinalIgnoreCase))
        {
            builder.Append('.');
        }
        else
        {
            builder.Append(" с.");
        }    }

    private static List<Author> ReadAuthors(ObjectValue source)
    {
        if (!source.Properties.TryGetValue("authors", out var value))
        {
            return [];
        }

        IReadOnlyList<DataValue> items = value is ArrayValue array
            ? array.Items
            : [value];

        return items
            .Select(item => BuiltinActions.AsString(item).Trim())
            .Where(item => item.Length > 0)
            .Select(ParseAuthor)
            .ToList();
    }

    private static Author ParseAuthor(string value)
    {
        var comma = value.IndexOf(',');
        if (comma > 0)
        {
            var surname = value[..comma].Trim();
            var initials = value[(comma + 1)..].Trim();
            return new Author($"{surname}, {initials}", $"{initials} {surname}");
        }

        var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2 && parts[0].EndsWith('.'))
        {
            var surname = parts[^1];
            var initials = string.Join(' ', parts[..^1]);
            return new Author($"{surname}, {initials}", $"{initials} {surname}");
        }

        return new Author(value, value);
    }

    private static string ReadString(ObjectValue source, string key) =>
        source.Properties.TryGetValue(key, out var value)
            ? Normalize(BuiltinActions.AsString(value))
            : string.Empty;

    private static string Normalize(string value) =>
        Whitespace.Replace(value.Trim(), " ");

    private static string EnsurePeriod(string value)
    {
        if (value.Length == 0)
        {
            return value;
        }

        return value[^1] is '.' or '?' or '!' ? value : value + ".";
    }

    private static string? WarnAndNull(BuilderContext context, string message)
    {
        Warn(context, message);
        return null;
    }

    private static void Warn(BuilderContext context, string message) =>
        context.Diagnostics.Warning(
            message,
            context.CurrentPosition,
            null,
            context.CurrentLength,
            "docsrc.source-field");

    private sealed record Author(string Canonical, string Display);
}

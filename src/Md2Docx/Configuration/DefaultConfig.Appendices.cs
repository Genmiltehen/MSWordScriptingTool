using DocumentFormat.OpenXml;
using Md2Docx.Evaluation;
using Md2Docx.Language;

namespace Md2Docx.Configuration;

public static partial class DefaultConfig
{
    [Directive("APPENDIX", /*lang=json*/ """
        {
          "id?": "string",
          "name?": "string",
          "letter?": "string",
          "title": "string",
          "type?": "string",
          "font?": "int"
        }
        """)]
    public static void Appendix(BuilderContext context, DataValue argument)
    {
        var options = ReadAppendixOptions(context, argument, "APPENDIX");
        if (options is null)
        {
            return;
        }

        RenderAppendix(context, options);
    }

    [Directive("REGISTER_APPENDIX", /*lang=json*/ """
        {
          "id?": "string",
          "name?": "string",
          "letter?": "string",
          "title": "string",
          "type?": "string",
          "font?": "int"
        }
        """)]
    [Directive("REGISTER_APENDIX", /*lang=json*/ """
        {
          "id?": "string",
          "name?": "string",
          "letter?": "string",
          "title": "string",
          "type?": "string",
          "font?": "int"
        }
        """)]
    public static void RegisterAppendix(BuilderContext context, DataValue argument)
    {
        if (context.CapturingAppendix is not null || context.ConstructingAppendix)
        {
            context.Diagnostics.Warning(
                "@REGISTER_APPENDIX не может быть вложенным.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-nested");
            return;
        }

        var options = ReadAppendixOptions(context, argument, "REGISTER_APPENDIX");
        if (options is null)
        {
            return;
        }

        if (options.Id.Length == 0)
        {
            context.Diagnostics.Warning(
                "REGISTER_APPENDIX: поле id обязательно для ссылок и порядка приложений.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-id");
        }
        else if (context.RegisteredAppendices.Any(
                     item => string.Equals(item.Options.Id, options.Id, StringComparison.Ordinal)))
        {
            context.Diagnostics.Warning(
                $"REGISTER_APPENDIX: id «{options.Id}» уже зарегистрирован; "
                + "второе приложение с этим id не будет собрано.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-duplicate-id");
        }

        context.RegisterAppendix(options);
    }

    [Directive("END_APPENDIX", /*lang=json*/ """[]""")]
    [Directive("END_APENDIX", /*lang=json*/ """[]""")]
    public static void EndAppendix(BuilderContext context, DataValue argument)
    {
        if (context.CapturingAppendix is null)
        {
            context.Diagnostics.Warning(
                "@END_APPENDIX без открывающего @REGISTER_APPENDIX.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-end");
            return;
        }

        context.EndAppendixCapture();
    }

    [Directive("CONSTRUCT_APPENDIX", /*lang=json*/ """[]""")]
    [Directive("CONSTRUCT_APENDIX", /*lang=json*/ """[]""")]
    public static void ConstructAppendix(BuilderContext context, DataValue argument)
    {
        if (context.CapturingAppendix is not null)
        {
            context.Diagnostics.Warning(
                "APPENDIX: не найден @END_APPENDIX; тело приложения закрыто автоматически.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-end");
            context.EndAppendixCapture();
        }

        if (context.ConstructingAppendix)
        {
            context.Diagnostics.Warning(
                "@CONSTRUCT_APPENDIX не может вызываться внутри приложения.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-nested");
            return;
        }

        if (context.AppendixConstructed)
        {
            context.Diagnostics.Warning(
                "@CONSTRUCT_APPENDIX уже вызван; повторный вызов пропущен.",
                context.CurrentPosition,
                null,
                context.CurrentLength,
                "docsrc.appendix-duplicate");
            return;
        }

        var registrations = context.RegisteredAppendices;
        if (registrations.Count == 0)
        {
            return;
        }

        foreach (var registration in registrations.Where(item => !item.EndSeen))
        {
            context.Diagnostics.Warning(
                "APPENDIX: не найден @END_APPENDIX; тело приложения закрыто автоматически.",
                registration.Options.Position,
                null,
                registration.Options.Length,
                "docsrc.appendix-end");
        }

        var ordered = context.GetAppendicesInMentionOrder();
        context.BeginAppendixConstruction();
        try
        {
            foreach (var registration in ordered)
            {
                AddPageBreak(context);
                var letter = context.EnterAppendix(registration.Options.Id);
                context.Document.Add(new AppendixStartBlock(letter));
                AddAppendixHeader(context, registration.Options, letter);
                context.AppendixBodyEvaluator?.Invoke(registration);
            }

            var included = new HashSet<string>(
                ordered.Select(item => item.Key), StringComparer.Ordinal);
            foreach (var registration in registrations.Where(item => !included.Contains(item.Key)))
            {
                var id = registration.Options.Id.Length > 0
                    ? $"«{registration.Options.Id}»"
                    : "<без id>";
                context.Diagnostics.Warning(
                    $"APPENDIX: приложение {id} не имеет ссылок и не вставлено.",
                    registration.Options.Position,
                    null,
                    registration.Options.Length,
                    "docsrc.appendix-unused");
            }
        }
        finally
        {
            context.EndAppendixConstruction();
            context.LeaveAppendix();
            context.MarkAppendixConstructed();
        }
    }

    // Разрыв страницы внутри приложения без смены буквы и счётчиков.
    [Directive("APPENDIX_SECTION", /*lang=json*/ """[]""")]
    public static void AppendixSection(BuilderContext context, DataValue argument) => AddPageBreak(context);
}

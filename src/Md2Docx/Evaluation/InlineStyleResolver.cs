using DocumentFormat.OpenXml.Wordprocessing;
using Md2Docx.Language;

namespace Md2Docx.Evaluation;

/// <summary>
/// Преобразует аргумент @JOIN в стиль абзаца и модификаторы текста.
/// Правила те же, что у @STYLE: строка — стиль абзаца, массив — стиль абзаца
/// (первый элемент) и модификаторы bold/italic (остальные элементы).
/// </summary>
public static class InlineStyleResolver
{
    public static InlineTextStyle? Resolve(DataValue? argument, BuilderContext context)
    {
        if (argument is null)
        {
            return null;
        }
        if (argument is StringValue { Value: "" } or ArrayValue { Items.Count: 0 })
        {
            return null;
        }

        if (argument is StringValue style)
        {
            WarnUnknownStyle(context, style.Value);
            return new InlineTextStyle(style.Value);
        }

        if (argument is ArrayValue items)
        {
            var styleKey = BuiltinActions.AsString(items.Items[0]);
            WarnUnknownStyle(context, styleKey);
            var (bold, italic) = ResolveModifiers(context, items.Items.Skip(1));
            return new InlineTextStyle(styleKey, bold, italic);
        }

        return null;
    }

    public static (bool Bold, bool Italic) ResolveModifiers(
        BuilderContext context,
        IEnumerable<DataValue> modifiers)
    {
        var bold = false;
        var italic = false;

        foreach (var item in modifiers)
        {
            var modifier = BuiltinActions.AsString(item);
            switch (modifier)
            {
                case "bold":
                case "b":
                    bold = true;
                    break;
                case "italic":
                case "i":
                    italic = true;
                    break;
                case "bi":
                    bold = true;
                    italic = true;
                    break;
                default:
                    if (context.Options.Styles.TryGetValue(modifier, out var modifierStyleId)
                        && context.Options.StyleDefinitions.TryGetValue(modifierStyleId, out var modifierStyle))
                    {
                        var runProperties = modifierStyle.GetFirstChild<StyleRunProperties>();
                        if (runProperties?.GetFirstChild<Bold>() is not null) bold = true;
                        if (runProperties?.GetFirstChild<Italic>() is not null) italic = true;
                    }
                    else
                    {
                        context.Diagnostics.Warning(
                            $"Неизвестный модификатор стиля «{modifier}».",
                            context.CurrentPosition,
                            null,
                            context.CurrentLength);
                    }
                    break;
            }
        }

        return (bold, italic);
    }

    private static void WarnUnknownStyle(BuilderContext context, string styleKey)
    {
        if (!context.Options.Styles.ContainsKey(styleKey))
        {
            context.Diagnostics.Warning(
                $"Неизвестный тип стиля «{styleKey}».",
                context.CurrentPosition,
                null,
                context.CurrentLength);
        }
    }
}

using System.Globalization;
using System.Text.Json;

namespace ZenithBeep.DisCatSharp;

internal sealed record VerificationAnswer(string Question, string Value);

internal sealed record VerificationQuestion(string Label, string Kind, string[] Options)
{
    public const int Limit = 5;
    public const string Text = "text", Single = "single", Multiple = "multiple";

    public static VerificationQuestion[] Read(string json)
    {
        // Previously QuestionsJson was an array of plain question strings.
        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String
            ? new VerificationQuestion(item.GetString()!, Text, [])
            : item.Deserialize<VerificationQuestion>() ?? throw new JsonException("Invalid verification question.")).ToArray();
    }

    public static string? Validate(VerificationQuestion[] questions)
    {
        if (questions.Length is < 1 or > Limit) return "В анкете должно быть от 1 до 5 вопросов.";
        for (var i = 0; i < questions.Length; i++)
        {
            var q = questions[i];
            var prefix = $"Вопрос {i + 1}. ";
            if (string.IsNullOrWhiteSpace(q.Label) || q.Label.Length > 45 || q.Label.Any(char.IsControl))
                return prefix + "Введите вопрос в одну строку, до 45 символов.";
            if (q.Kind == Text && q.Options.Length == 0) continue;
            if (q.Kind is not (Single or Multiple)) return prefix + "Выберите тип ответа.";
            if (q.Options.Length is < 2 or > 25 ||
                q.Options.Any(o => string.IsNullOrWhiteSpace(o) || o.Length > 100 || o.Any(char.IsControl)))
                return prefix + "Укажите от 2 до 25 вариантов, каждый до 100 символов.";
            if (q.Options.Distinct(StringComparer.OrdinalIgnoreCase).Count() != q.Options.Length)
                return prefix + "Варианты ответа не должны повторяться.";
            // All choices must fit together into one Discord embed field.
            if (q.Kind == Multiple && string.Join("\n", q.Options).Length > 1024)
                return prefix + "Сократите варианты до 1024 символов вместе с переносами строк.";
        }
        return null;
    }

    public static string OptionId(int index) => index.ToString(CultureInfo.InvariantCulture);

    public string? Resolve(string? text, string[]? selections)
    {
        if (Kind == Text)
        {
            var value = text?.Trim();
            return selections is null && value?.Length is > 0 and <= 500 ? value : null;
        }
        if (text is not null || Kind is not (Single or Multiple) || selections is not { Length: > 0 }
            || selections.Length > Options.Length || (Kind == Single && selections.Length != 1)) return null;

        var selected = selections.ToHashSet(StringComparer.Ordinal);
        if (selected.Count != selections.Length) return null;
        var labels = Options.Where((_, index) => selected.Contains(OptionId(index))).ToArray();
        return labels.Length == selections.Length ? string.Join("\n", labels) : null;
    }
}

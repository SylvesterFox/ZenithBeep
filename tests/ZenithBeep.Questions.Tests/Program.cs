using System.Text.Json;
using ZenithBeep.DisCatSharp;

var old = VerificationQuestion.Read("""["Имя","Откуда вы?"]""");
Check(old.Length == 2 && old.All(q => q.Kind == "text") && old[1].Label == "Откуда вы?", "Legacy JSON");
var text = old[0];
var single = new VerificationQuestion("Выберите игру", "single", ["A", "B", "C"]);
var multi = single with { Kind = "multiple" };
VerificationQuestion[] questions = [text, old[1], single, multi, text];
Check(VerificationQuestion.Validate(questions) is null, "Five questions");
Check(VerificationQuestion.Validate([]) != null && VerificationQuestion.Validate([..questions, text]) != null, "Question count");
Check(VerificationQuestion.Validate([text with { Label = new string('a',46) }]) != null, "Label limit");
Check(VerificationQuestion.Validate([text with { Kind = "unknown" }]) != null, "Unknown kind");
Check(VerificationQuestion.Validate([single with { Options = ["A","a"] }]) != null, "Duplicate option");
Check(VerificationQuestion.Validate([single with { Options = ["A"] }]) != null, "Missing choice");
var choices = Enumerable.Range(0, 25).Select(n => $"Answer {n}").ToArray();
Check(VerificationQuestion.Validate([multi with { Options = choices }]) is null, "25 choices");
Check(VerificationQuestion.Validate([single with { Options = [..choices,"extra"] }]) != null, "Too many choices");
Check(VerificationQuestion.Validate([multi with { Options = choices.Select(c => c.PadRight(80,'a')).ToArray() }]) != null,
    "Prevent embed overflow");
var saved = VerificationQuestion.Read(JsonSerializer.Serialize(questions));
Check(saved[2].Options.SequenceEqual(single.Options) && saved[3].Kind == "multiple", "Round trip");
Check(text.Resolve(" Привет ", null) == "Привет" && text.Resolve(" ", null) == null, "Text validation");
Check(text.Resolve(new string('x',501), null) == null, "Text limit");
Check(single.Resolve(null, ["1"]) == "B" && single.Resolve(null, ["0","1"]) == null, "Single selection");
Check(multi.Resolve(null, ["2","0"]) == "A\nC", "Selection labels in configured order");
Check(multi.Resolve(null, ["2","2"]) == null && multi.Resolve(null, ["3"]) == null, "Forged selections");
Check(multi.Resolve(null, []) == null && multi.Resolve("A", null) == null && text.Resolve(null, ["0"]) == null,
    "Missing or wrong component type");
Check(JsonSerializer.Deserialize<VerificationAnswer[]>("""[{"Question":"Q","Value":"A"}]""")!.Single().Value == "A",
    "Legacy application answers");

static void Check(bool success, string scenario)
{
    if (!success) throw new Exception(scenario);
    Console.WriteLine($"PASS {scenario}");
}

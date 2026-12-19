using LotusSound.Core.Audio;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;

namespace LotusSound.Core.Realtek;

public sealed record AutoLearnResult(bool Saved, string? ProblemKey);

public sealed partial class RetaskService
{
    public const string AutoKind = "realtek-console-autolearn";

    /// <summary>
    /// Automatic learning (no teaching): with the jacks the user declared (caixa in one rear jack, fone in another), Lotus Sound
    /// turns one console list at a time into an output and the others into inputs, and reads which rear jack Windows then lists
    /// on the Realtek output. That finds the list of each jack. Then "caixa" = only the caixa jack plays, "fone" = only the fone
    /// jack plays, both checked by the jacks Windows reports. The console ends as it was found; everything is in the journal.
    /// </summary>
    public async Task<AutoLearnResult> AutoLearnAsync(string speakersColor, string headphonesColor, CancellationToken cancellation)
    {
        if (string.Equals(speakersColor, headphonesColor, StringComparison.OrdinalIgnoreCase)) return new(false, "Retask_Problem_AutoSameJack");
        var before = await ReadAudioAsync(cancellation);
        var device = FindDevice(before);
        if (device is null) return new(false, "Retask_Problem_NoRealtek");
        if (!console.IsInstalled) return new(false, "Retask_Problem_Console_NotInstalled");
        var wasOpen = console.IsOpen;
        var (page, problem) = await console.ReadJackPageAsync(cancellation);
        if (page is null) return new(false, $"Retask_Problem_Console_{problem}");

        // Lists that can be both an output and an input: the rear jacks that can carry caixa or fone.
        var usable = page.Lists.Where(l => l.Enabled && ConsoleOptions.Find(l.Options, ConsoleOptions.Output) is not null
                                                    && ConsoleOptions.Find(l.Options, ConsoleOptions.Input) is not null).ToList();
        if (usable.Count < 2) { CloseIfOpened(wasOpen); return new(false, "Retask_Problem_AutoUnsupported"); }
        var original = page.Lists.Where(l => l.Enabled && l.Selected is not null).Select(l => new ConsoleChoice(l.Index, l.Selected!))
            .OrderBy(c => ConsoleOptions.IsInput(c.Option)).ToList();

        var op = journal.Begin(new OperationDraft(Module, AutoKind, $"{speakersColor}|{headphonesColor}",
            Json(new { choices = original, jacks = RearOutputs(before) })));
        journal.MarkApplied(op.Id, Json(new { trying = usable.Select(l => l.Index) }));
        try
        {
            // 1. Which list is which jack.
            var now = page.Lists.ToDictionary(l => l.Index, l => l.Selected);
            string? Current(ConsoleList l) => now[l.Index];
            var listOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var list in usable)
            {
                // This list plays; any other list that plays now becomes line in; inputs (the mic) are left alone.
                var trial = usable.Where(l => l.Index == list.Index || !ConsoleOptions.IsInput(Current(l)))
                    .Select(l => l.Index == list.Index ? Out(l) : In(l)).OrderBy(c => c.Option == In(list).Option).ToList();
                var only = await ApplyAndReadAsync(page.PageId, trial, cancellation);
                foreach (var c in trial) now[c.Index] = c.Option;
                if (only is null) return await GiveUpAsync(op.Id, page.PageId, original, wasOpen, "Retask_Problem_Console_Unresponsive");
                var colors = RearOutputs(only);
                if (colors.Count == 1) listOf[colors[0]] = list.Index;
                if (listOf.ContainsKey(speakersColor) && listOf.ContainsKey(headphonesColor)) break;
            }
            if (!listOf.TryGetValue(speakersColor, out var speakersList) || !listOf.TryGetValue(headphonesColor, out var headphonesList))
                return await GiveUpAsync(op.Id, page.PageId, original, wasOpen, "Retask_Problem_AutoNoMatch");

            // 2. Each state plays on one jack only; every other list stays as the user had it.
            List<ConsoleChoice> State(int playing, int silent) => original
                .Select(c => c.Index == playing ? Out(usable.First(l => l.Index == playing))
                           : c.Index == silent ? In(usable.First(l => l.Index == silent)) : c)
                .OrderBy(c => ConsoleOptions.IsInput(c.Option)).ToList(); // outputs first: the console never has nothing playing

            var speakers = State(speakersList, headphonesList);
            var headphones = State(headphonesList, speakersList);
            var asSpeakers = await ApplyAndReadAsync(page.PageId, speakers, cancellation);
            var asHeadphones = await ApplyAndReadAsync(page.PageId, headphones, cancellation);
            var endpoint = asSpeakers?.Endpoints.FirstOrDefault(e => e.IsRealtek && e.JacksAvailable && Rear(e).Contains(speakersColor, StringComparer.OrdinalIgnoreCase));
            var sigSpeakers = endpoint is null ? null : JackSignature.From(asSpeakers!, endpoint.Id);
            var sigHeadphones = endpoint is null || asHeadphones is null ? null : JackSignature.From(asHeadphones, endpoint.Id);
            if (sigSpeakers is null || sigHeadphones is null || sigSpeakers.SameAs(sigHeadphones)
                || !RearOutputs(asHeadphones!).SequenceEqual([headphonesColor], StringComparer.OrdinalIgnoreCase))
                return await GiveUpAsync(op.Id, page.PageId, original, wasOpen, "Retask_Problem_NoSignature");

            // 3. Back to how it was found, then save.
            await console.ApplyAsync(page.PageId, original, CancellationToken.None);
            store.Save(new LearnedRetask(device, page.PageId, page.Lists.Count, speakers, headphones, sigSpeakers, sigHeadphones, clock.GetUtcNow()));
            journal.RecordVerification(op.Id, CheckResult.Ok("jacks-match"), Json(new { speakers, headphones, speakersJacks = sigSpeakers, headphonesJacks = sigHeadphones }));
            CloseIfOpened(wasOpen);
            return new(true, null);
        }
        catch (Exception) when (!cancellation.IsCancellationRequested)
        {
            return await GiveUpAsync(op.Id, page.PageId, original, wasOpen, "Retask_Problem_Unexpected");
        }
    }

    private static ConsoleChoice Out(ConsoleList l) => new(l.Index, ConsoleOptions.Find(l.Options, ConsoleOptions.Output)!);
    private static ConsoleChoice In(ConsoleList l) => new(l.Index, ConsoleOptions.Find(l.Options, ConsoleOptions.Input)!);

    private static IReadOnlyList<string> Rear(AudioEndpoint e) =>
        e.Jacks.Where(j => j.Location == JackLocation.Rear && j.HasColor).Select(j => j.ColorHex).ToList();

    /// <summary>Rear jack colors Windows lists on Realtek outputs now, sorted.</summary>
    private static List<string> RearOutputs(AudioSnapshot s) =>
        s.Endpoints.Where(e => e.IsRealtek && e.JacksAvailable && e.State == EndpointState.Active).SelectMany(Rear)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Applies, then waits until Windows lists a new set of rear jacks (or the wait ends) and returns that reading.</summary>
    private async Task<AudioSnapshot?> ApplyAndReadAsync(string pageId, IReadOnlyList<ConsoleChoice> choices, CancellationToken cancellation)
    {
        var before = RearOutputs(await ReadAudioAsync(cancellation));
        if (await console.ApplyAsync(pageId, choices, cancellation) != ConsoleProblem.None) return null;
        var started = clock.GetUtcNow();
        while (true)
        {
            AudioSnapshot? s = null;
            try { s = await ReadAudioAsync(cancellation); } catch (Exception) when (!cancellation.IsCancellationRequested) { }
            var waited = clock.GetUtcNow() - started;
            if (s is not null && (!RearOutputs(s).SequenceEqual(before) || waited >= timing.MaxWait)) return s;
            if (waited >= timing.MaxWait) return null;
            await Task.Delay(timing.Poll, cancellation);
        }
    }

    private async Task<AutoLearnResult> GiveUpAsync(Guid opId, string pageId, IReadOnlyList<ConsoleChoice> original, bool wasOpen, string problemKey)
    {
        var back = await console.ApplyAsync(pageId, original, CancellationToken.None);
        journal.RecordVerification(opId, CheckResult.Failure(problemKey), Json(new { revert = back.ToString() }));
        if (back == ConsoleProblem.None) journal.MarkReverted(opId, Json(new { revert = "automatic" }));
        CloseIfOpened(wasOpen);
        return new(false, problemKey);
    }

    private void CloseIfOpened(bool wasOpen) { if (!wasOpen) console.Close(); }
}

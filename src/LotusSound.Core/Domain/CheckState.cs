namespace LotusSound.Core.Domain;

/// <summary>The four standard states of any check (master prompt 4.8). There is no "OK" without a verification.</summary>
public enum CheckState { Ok, Warning, Failure, NotVerified }

/// <summary>A check result. NotVerified must always say why ("indisponível" is one possible reason).</summary>
public sealed record CheckResult
{
    public CheckState State { get; }
    public string? Reason { get; }

    private CheckResult(CheckState state, string? reason) { State = state; Reason = reason; }

    public static CheckResult Ok(string? evidence = null) => new(CheckState.Ok, evidence);
    public static CheckResult Warning(string reason) => new(CheckState.Warning, Require(reason));
    public static CheckResult Failure(string reason) => new(CheckState.Failure, Require(reason));
    public static CheckResult NotVerified(string reason) => new(CheckState.NotVerified, Require(reason));

    private static string Require(string reason) =>
        string.IsNullOrWhiteSpace(reason) ? throw new ArgumentException("A reason is required.", nameof(reason)) : reason;

    public static string TextKey(CheckState state) => state switch
    {
        CheckState.Ok => "State_Ok",
        CheckState.Warning => "State_Warning",
        CheckState.Failure => "State_Failure",
        _ => "State_NotVerified"
    };
}

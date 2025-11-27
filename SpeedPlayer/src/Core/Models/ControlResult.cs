namespace SpeedPlayer.Core.Models;

public readonly record struct ControlResult(bool Accepted, string? Reason = null)
{
    public static ControlResult Ok() => new(true, null);
    public static ControlResult Reject(string reason) => new(false, reason);
}

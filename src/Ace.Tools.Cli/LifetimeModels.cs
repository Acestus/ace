namespace Ace.Tools.Cli;

public sealed record LifetimeParticipant(string Id, string Name);

public sealed record LifetimeSession(
    string ApiSubscriptionKey,
    string? SsoId,
    string? ProfileToken,
    string? ClientToken,
    string? Jwe,
    IReadOnlyList<LifetimeParticipant> Participants);

public static class LifetimeBookingGuard
{
    public static bool CanBook(bool confirmed) => confirmed;
}

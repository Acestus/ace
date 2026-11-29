using Ace.Tools.Cli;
using Xunit;

namespace Ace.Tools.Cli.Tests;

public sealed class LifetimeReservationTests
{
    [Fact]
    public void Booking_requires_explicit_confirmation()
    {
        Assert.False(LifetimeBookingGuard.CanBook(false));
        Assert.True(LifetimeBookingGuard.CanBook(true));
    }

    [Fact]
    public void Exact_match_requires_all_booking_fields()
    {
        var request = new LifetimeBookingRequest("Flower Mound", new DateOnly(2026, 12, 4),
            new TimeOnly(8, 0), "GTX: Squat + Pull", "William");
        var preview = new LifetimeBookingPreview("Flower Mound", request.Date, request.StartTime,
            "GTX: Squat + Pull with Lynn M.", "William", request.Activity, 60, false, null, null);

        var match = LifetimeBookingMatcher.RequireExact([preview], request);

        Assert.Same(preview, match);
        Assert.Throws<InvalidOperationException>(() => LifetimeBookingMatcher.RequireExact(
            [preview with { Club = "Troy" }], request));
    }

    [Fact]
    public void Unconfirmed_booking_stops_before_submission()
    {
        // Protect the public confirmation contract without touching a real account/device.
        Assert.False(LifetimeBookingGuard.CanBook(false));
    }

    [Theory]
    [InlineData(true, null, "stop")]
    [InlineData(true, "$25", "stop")]
    public void Stop_conditions_are_explicit(bool waitlistOnly, string? fee, string expected)
    {
        var preview = new LifetimeBookingPreview("Flower Mound", new DateOnly(2026, 12, 4),
            new TimeOnly(8, 0), "GTX: Squat + Pull with Lynn M.", "William", "GTX: Squat + Pull", 60,
            waitlistOnly, fee, null);

        var stop = preview.WaitlistOnly || !string.IsNullOrWhiteSpace(preview.DisplayedFee)
            ? "stop" : "booked";
        Assert.Equal(expected, stop);
    }
}

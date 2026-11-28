using System.Text.Json;
using Ace.Tools.Cli;
using Xunit;

namespace Ace.Tools.Cli.Tests;

public sealed class LifetimeScheduleTests
{
    [Fact]
    public void Builds_schedule_url_from_location_route()
    {
        var uri = LifetimeScheduleLocation.BuildScheduleUri("tx/flower-mound");

        Assert.Equal(
            "https://www.lifetime.life/locations/tx/flower-mound/schedules.html",
            uri.AbsoluteUri);
    }

    [Fact]
    public void Builds_schedule_url_from_official_location_page()
    {
        var uri = LifetimeScheduleLocation.BuildScheduleUri(
            "https://www.lifetime.life/locations/tx/flower-mound.html");

        Assert.Equal(
            "https://www.lifetime.life/locations/tx/flower-mound/schedules.html",
            uri.AbsoluteUri);
    }

    [Fact]
    public void Builds_schedule_url_from_official_schedule_page()
    {
        var uri = LifetimeScheduleLocation.BuildScheduleUri(
            "https://www.lifetime.life/locations/tx/flower-mound/schedules.html");

        Assert.Equal(
            "https://www.lifetime.life/locations/tx/flower-mound/schedules.html",
            uri.AbsoluteUri);
    }

    [Theory]
    [InlineData("https://example.com/locations/tx/flower-mound")]
    [InlineData("http://www.lifetime.life/locations/tx/flower-mound")]
    [InlineData("https://www.lifetime.life.evil.test/locations/tx/flower-mound")]
    [InlineData("tx/../account")]
    [InlineData("https://www.lifetime.life/locations/tx/flower-mound?redirect=evil")]
    [InlineData("https://www.lifetime.life/account.html")]
    public void Rejects_untrusted_or_invalid_club_locations(string value)
    {
        Assert.Throws<ArgumentException>(() => LifetimeScheduleLocation.BuildScheduleUri(value));
    }

    [Fact]
    public void Finds_the_exact_date_button_label()
    {
        var labels = new[]
        {
            "M 30 MONDAY NOVEMBER 30",
            "F 4 FRIDAY DECEMBER 4",
            "F 14 FRIDAY DECEMBER 14"
        };

        var index = LifetimeScheduleParser.FindDateButtonIndex(labels, new DateOnly(2026, 12, 4));

        Assert.Equal(1, index);
        Assert.Equal("FRIDAY DECEMBER 4", LifetimeScheduleParser.BuildDateButtonLabel(new DateOnly(2026, 12, 4)));
    }

    [Fact]
    public void Missing_date_button_fails_explicitly()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            LifetimeScheduleParser.FindDateButtonIndex(
                ["M 30 MONDAY NOVEMBER 30"],
                new DateOnly(2026, 12, 4)));

        Assert.Contains("date", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Parses_only_matching_schedule_cards_as_local_times()
    {
        var entries = LifetimeScheduleParser.ParseScheduleCards(
            [
                "6:00 AM 60 MIN GTX: SQUAT + PULL w/ MeMe S. TOGGLE CLASS DETAILS",
                "8:00 AM 60 MIN LIFT w/ Lynn M. TOGGLE CLASS DETAILS",
                "12:00 PM 60 MIN GTX: SQUAT + PULL w/ Victor H. TOGGLE CLASS DETAILS"
            ],
            new DateOnly(2026, 12, 4),
            "gtx");

        Assert.Collection(
            entries,
            entry =>
            {
                Assert.Equal(new DateOnly(2026, 12, 4), entry.Date);
                Assert.Equal("6:00 AM", entry.StartTime);
                Assert.Equal(60, entry.DurationMinutes);
                Assert.Equal("GTX: SQUAT + PULL w/ MeMe S.", entry.Name);
            },
            entry =>
            {
                Assert.Equal("12:00 PM", entry.StartTime);
                Assert.Equal("GTX: SQUAT + PULL w/ Victor H.", entry.Name);
            });
    }

    [Fact]
    public void Schedule_entry_does_not_claim_capacity_or_provider_booking_id()
    {
        var entry = Assert.Single(LifetimeScheduleParser.ParseScheduleCards(
            ["6:00 AM 60 MIN GTX: SQUAT + PULL w/ MeMe S. TOGGLE CLASS DETAILS"],
            new DateOnly(2026, 12, 4),
            "GTX"));

        var json = JsonSerializer.Serialize(entry);

        Assert.DoesNotContain("remainingSpots", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"id\"", json, StringComparison.OrdinalIgnoreCase);
    }
}

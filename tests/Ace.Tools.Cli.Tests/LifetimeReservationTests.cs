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

}

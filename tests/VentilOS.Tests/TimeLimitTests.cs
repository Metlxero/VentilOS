using VentilOS.Core.Safety;

namespace VentilOS.Tests;

public class TimeLimitTests
{
    [Fact]
    public void A_step_that_never_returns_does_not_block()
    {
        using var never = new ManualResetEventSlim();
        Assert.False(TimeLimit.Run(never.Wait, TimeSpan.FromMilliseconds(50)));
        never.Set();
    }

    [Fact]
    public void A_step_that_ends_is_reported_as_done()
    {
        var done = false;
        Assert.True(TimeLimit.Run(() => done = true, TimeSpan.FromSeconds(10)));
        Assert.True(done);
    }

    [Fact]
    public void An_error_reaches_the_caller() =>
        Assert.Throws<IOException>(() => TimeLimit.Run(() => throw new IOException(), TimeSpan.FromSeconds(10)));
}

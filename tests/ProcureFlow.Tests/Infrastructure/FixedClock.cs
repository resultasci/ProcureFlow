using ProcureFlow.Business.Common;

namespace ProcureFlow.Tests.Infrastructure;

public sealed class FixedClock : IDateTimeProvider
{
    public FixedClock(DateTime now) => Now = now;
    public DateTime Now { get; set; }
    public DateTime Today => Now.Date;
}

using Amisona.Core.Engine;

namespace Amisona.Core.Windows;

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}

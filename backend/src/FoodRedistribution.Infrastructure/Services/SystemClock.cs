using FoodRedistribution.Application.Common.Interfaces;

namespace FoodRedistribution.Infrastructure.Services;

public class SystemClock : IDateTimeProvider
{
    public DateTime UtcNow => DateTime.UtcNow;
}

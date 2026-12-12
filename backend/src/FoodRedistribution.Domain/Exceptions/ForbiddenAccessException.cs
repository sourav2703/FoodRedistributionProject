namespace FoodRedistribution.Domain.Exceptions;

public class ForbiddenAccessException : Exception
{
    public ForbiddenAccessException(string message) : base(message)
    {
    }

    public string? Code { get; init; }
}

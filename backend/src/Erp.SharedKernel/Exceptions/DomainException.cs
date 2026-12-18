namespace Erp.SharedKernel.Exceptions;

// Raised by aggregates when an invariant would be broken; the API maps it to an ErrorResponse with this code and status.
public class DomainException : Exception
{
    public DomainException(string code, string message, int statusCode = 409)
        : base(message)
    {
        Code = code;
        StatusCode = statusCode;
    }

    public string Code { get; }

    public int StatusCode { get; }
}

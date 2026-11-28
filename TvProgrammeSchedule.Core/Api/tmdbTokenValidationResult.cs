using System.Net;

namespace TvProgrammeSchedule.Core.Api;

public enum tmdbTokenStatus
{
    valid,
    missing,
    invalid,
    rateLimited,
    unavailable
}

public sealed class tmdbTokenValidationResult
{
    public tmdbTokenStatus status { get; }
    public string message { get; }
    public bool isValid => status == tmdbTokenStatus.valid;
    public HttpStatusCode? httpStatus { get; }

    internal tmdbTokenValidationResult(tmdbTokenStatus status, string message, HttpStatusCode? httpStatus = null)
    {
        this.status = status;
        this.message = message;
        this.httpStatus = httpStatus;
    }
}

public sealed class tmdbTokenValidationException : HttpRequestException
{
    public tmdbTokenValidationResult validationResult { get; }

    internal tmdbTokenValidationException(tmdbTokenValidationResult result)
        : base(result.message, null, result.httpStatus)
    {
        validationResult = result;
    }
}

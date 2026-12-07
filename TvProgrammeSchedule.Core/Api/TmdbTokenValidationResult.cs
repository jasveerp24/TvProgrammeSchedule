using System.Net;

namespace TvProgrammeSchedule.Core.Api;

public enum TmdbTokenStatus
{
    valid,
    missing,
    invalid,
    rateLimited,
    unavailable
}

public sealed class TmdbTokenValidationResult
{
    public TmdbTokenStatus status { get; }
    public string message { get; }
    public bool isValid => status == TmdbTokenStatus.valid;
    public HttpStatusCode? httpStatus { get; }

    internal TmdbTokenValidationResult(TmdbTokenStatus status, string message, HttpStatusCode? httpStatus = null)
    {
        this.status = status;
        this.message = message;
        this.httpStatus = httpStatus;
    }
}

public sealed class TmdbTokenValidationException : HttpRequestException
{
    public TmdbTokenValidationResult validationResult { get; }

    internal TmdbTokenValidationException(TmdbTokenValidationResult result)
        : base(result.message, null, result.httpStatus)
    {
        validationResult = result;
    }
}

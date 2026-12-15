using System.Net;

namespace TvProgrammeSchedule.Core.Api;

// The possible outcomes of checking the TMDB token.
public enum TmdbTokenStatus
{
    valid,
    missing,
    invalid,
    rateLimited,
    unavailable
}

// The result of checking the TMDB token: a status and a message that is safe to show the user.
public sealed class TmdbTokenValidationResult
{
    // Whether the token is valid, missing, rejected or could not be checked.
    public TmdbTokenStatus status { get; }
    // A plain-English message about the result. It never contains the token.
    public string message { get; }
    // True when the token was accepted by TMDB.
    public bool isValid => status == TmdbTokenStatus.valid;
    // The HTTP status code TMDB returned, when there was one.
    public HttpStatusCode? httpStatus { get; }

    // Creates a result. Only the Api code creates these.
    internal TmdbTokenValidationResult(TmdbTokenStatus status, string message, HttpStatusCode? httpStatus = null)
    {
        this.status = status;
        this.message = message;
        this.httpStatus = httpStatus;
    }
}

// The error thrown when TMDB rejects the token or no token is set.
public sealed class TmdbTokenValidationException : HttpRequestException
{
    // The details of why the token failed.
    public TmdbTokenValidationResult validationResult { get; }

    // Creates the error from a failed validation result.
    internal TmdbTokenValidationException(TmdbTokenValidationResult result)
        : base(result.message, null, result.httpStatus)
    {
        validationResult = result;
    }
}

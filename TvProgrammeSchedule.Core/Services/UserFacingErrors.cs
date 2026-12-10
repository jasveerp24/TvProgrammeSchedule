using TvProgrammeSchedulingSystem.Data;

namespace TvProgrammeSchedulingSystem.Services;

// Keeps the WinForms presentation policy testable without a Windows Forms dependency.
public static class UserFacingErrors
{
    private const string TrustedMessageMarker =
        "TvProgrammeSchedulingSystem.UserFacingErrors.TrustedMessage";

    public const string GenericErrorMessage =
        "Something went wrong. Please try again or contact an administrator.";

    public const string DatabaseErrorMessage =
        "The operation could not be completed because of a database error. " +
        "Please try again or contact an administrator.";

    // Creates the existing ArgumentException type while marking its application-authored
    // message as safe to show. This preserves the services' exception contract.
    public static ArgumentException CreateException(
        string message, Exception? innerException = null)
    {
        var error = new ArgumentException(message, innerException);
        error.Data[TrustedMessageMarker] = true;
        return error;
    }

    public static string GetMessage(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);

        // Only explicitly trusted service messages may accompany a retained DB exception.
        if (error is ArgumentException safe &&
            safe.Data[TrustedMessageMarker] is true)
        {
            return safe.Message;
        }

                // if (DbErrors.ContainsDatabaseException(error))
        if (error is Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            return DatabaseErrorMessage;
        }

        if (error is UnauthorizedAccessException || error is ArgumentException)
        {
            return error.Message;
        }

        return GenericErrorMessage;
    }
}

using TvProgrammeSchedulingSystem.Data;

namespace TvProgrammeSchedulingSystem.Services;

// Keeps the WinForms presentation policy testable without a Windows Forms dependency.
public static class UserFacingErrors
{
    // A hidden marker stored on an exception to show that its message was written by us and is safe to show.
    private const string TrustedMessageMarker =
        "TvProgrammeSchedulingSystem.UserFacingErrors.TrustedMessage";

    // The message shown for an unexpected error.
    public const string GenericErrorMessage =
        "Something went wrong. Please try again or contact an administrator.";

    // The message shown when the database fails. The real database text is never shown.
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

    // Chooses the message to show the user for an exception: our own message, a safe database message, or a generic
    // one.
    public static string GetMessage(Exception error)
    {
        ArgumentNullException.ThrowIfNull(error);

        // Only explicitly trusted service messages may accompany a retained DB exception.
        if (error is ArgumentException safe &&
            safe.Data[TrustedMessageMarker] is true)
        {
            return safe.Message;
        }

        if (DbErrors.ContainsDatabaseException(error))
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

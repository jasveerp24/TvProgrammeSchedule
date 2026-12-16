using System;
using System.Collections.Generic;



namespace TvProgrammeSchedule.Core.Security
{
    // Checks usernames before they are saved or used to sign in.
    public static class UserValidator
    {
  
        // The longest username allowed, in characters.
        public const int maxUsernameLength = 50;
        
        // The message shown when the username is empty.
        public const string emptyUsernameMessage = "Username cannot be empty.";
        

        // Returns the username with spaces trimmed. Throws an ArgumentException when it is empty or longer than the
        // limit.
        public static string validateUsername(string username)
        {
            var errors = new List<string>();
            if (string.IsNullOrWhiteSpace(username))
            {
                errors.Add(emptyUsernameMessage);
            }
            else if (username.Trim().Length > maxUsernameLength)
            {
                errors.Add($"Username cannot be longer than {maxUsernameLength} characters.");
            }
            if (errors.Count > 0)
            {
                throw new ArgumentException(string.Join(Environment.NewLine, errors));
            }
            return username.Trim();
        }
    }
}

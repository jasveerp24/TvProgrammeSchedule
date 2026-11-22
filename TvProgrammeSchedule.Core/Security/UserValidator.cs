using System;
using System.Collections.Generic;



namespace TvProgrammeSchedule.Core.Security
{
    public static class UserValidator
    {
  
        public const int maxUsernameLength = 50;
        public const string emptyUsernameMessage = "Username cannot be empty.";
        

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

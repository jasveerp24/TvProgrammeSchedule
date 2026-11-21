using Microsoft.Identity.Client;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace TvProgrammeSchedule.Core.Security
{
    public static class PasswordValidator
    {
        // Matches test case TC_APP_020 ("at least 8 characters")
        public const int MinimumPasswordLength = 8;

        public static void validatePassword(string password)
        {
            var validationErrors = new List<string>();

            if (string.IsNullOrWhiteSpace(password))
            {
                validationErrors.Add("Password cannot be null or whitespace.");
            }
            if (password.Length < MinimumPasswordLength)
            {
                validationErrors.Add("Password must be at least " + MinimumPasswordLength + " characters long.");
            }
            if (!Regex.IsMatch(password, @"[A-Z]"))
            {
                validationErrors.Add("Password must contain at least one uppercase letter.");
            }
            if (!Regex.IsMatch(password, @"[a-z]"))
            {
                validationErrors.Add("Password must contain at least one lowercase letter.");
            }
            if (!Regex.IsMatch(password, @"\d"))
            {
                validationErrors.Add("Password must contain at least one digit.");
            }
            if (!Regex.IsMatch(password, @"[!@#$%^&*(),.?""':{}|<>]"))
            {
                validationErrors.Add("Password must contain at least one special character.");
            }

            if (validationErrors.Count > 0)
            {
                throw new ArgumentException("Invalid password: \n" + string.Join(" \n", validationErrors));
            }
        }
    }
}


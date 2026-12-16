using Microsoft.Identity.Client;
using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace TvProgrammeSchedule.Core.Security
{
    // Checks that a new password is strong enough before it is hashed and saved.
    public static class PasswordValidator
    {
        // Matches test case TC_APP_020 ("at least 8 characters")
        public const int MinimumPasswordLength = 8;

        // Short description of the rules below, for hints next to password fields
        public static readonly string RulesSummary =
            MinimumPasswordLength + "+ characters with A–Z, a–z, 0–9 and a symbol";

        // Throws an ArgumentException listing every rule the password breaks. Does nothing when the password is
        // acceptable.
        public static void validatePassword(string password)
        {
            // Stop here: the checks below would crash on a null password
            if (string.IsNullOrWhiteSpace(password))
            {
                throw new ArgumentException("Password cannot be null or whitespace.");
            }

            var validationErrors = new List<string>();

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


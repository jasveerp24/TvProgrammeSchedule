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
            if (password.Length < MinimumPasswordLength)
            {
                throw new ArgumentException("Password must be at least " + MinimumPasswordLength + " characters long.");
            }
            if (string.IsNullOrWhiteSpace(password))
            {
                throw new ArgumentException("Password cannot be null or whitespace.");
            }
            if (!Regex.IsMatch(password, @"[A-Z]"))
            {
                throw new ArgumentException("Password must contain at least one uppercase letter.");
            }
            if (!Regex.IsMatch(password, @"[a-z]"))
            {
                throw new ArgumentException("Password must contain at least one lowercase letter.");
            }
            if (!Regex.IsMatch(password, @"\d"))
            {
                throw new ArgumentException("Password must contain at least one digit.");
            }
            if (!Regex.IsMatch(password, @"[!@#$%^&*(),.?""':{}|<>]"))
            {
                throw new ArgumentException("Password must contain at least one special character.");
            }
        }
    }
}


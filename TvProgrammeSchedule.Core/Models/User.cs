<<<<<<< HEAD
using System;
using TvProgrammeSchedule.Core;

namespace TvProgrammeSchedule.Core.Models
{
    public class User
    {
        public int Id { get; set; }
        public string Username { get; set; }
        public string DisplayName { get; set; }
        public string Email { get; set; }
        public UserRole Role { get; set; }
        public bool Active { get; set; }
        public string LastLogin { get; set; }
    }
}
=======
﻿using System;

namespace TvProgrammeSchedulingSystem.Models
{
    public class User
    {
        public int UserId { get; }
        public string Username { get; }
        public string PasswordHash { get; }
        public UserRole Role { get; }

        public User(
            int userId,
            string username,
            string passwordHash,
            UserRole role)
        {
            if (userId <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(userId),
                    "User ID must be a positive number.");
            }

            if (string.IsNullOrWhiteSpace(username))
            {
                throw new ArgumentException(
                    "Username cannot be empty.",
                    nameof(username));
            }

            if (string.IsNullOrWhiteSpace(passwordHash))
            {
                throw new ArgumentException(
                    "Password hash cannot be empty.",
                    nameof(passwordHash));
            }

            if (!Enum.IsDefined(typeof(UserRole), role))
            {
                throw new ArgumentException(
                    "The selected role is invalid.",
                    nameof(role));
            }

            UserId = userId;
            Username = username.Trim();
            PasswordHash = passwordHash;
            Role = role;
        }

        public bool HasRole(UserRole requestedRole)
        {
            return Role == requestedRole;
        }
    }
}
>>>>>>> origin/feature-preetish

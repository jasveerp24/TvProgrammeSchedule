using System;
using TvProgrammeSchedule.Core.Preview;

namespace TvProgrammeSchedule.Core.Preview.Models
{
    public class User
    {
        public int Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public UserRole Role { get; set; }
        public bool Active { get; set; }
        public string LastLogin { get; set; } = string.Empty;
    }
}

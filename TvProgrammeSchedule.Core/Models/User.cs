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

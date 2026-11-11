using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using TvProgrammeSchedule.Core.Preview;
using TvProgrammeSchedule.Core.Preview.Models;

namespace TvProgrammeSchedule.Core.Preview.Data
{

    // Interface = connection point for teammates' SQL/database and search logic.
    // All calls receive the signed-in user. Real services MUST enforce permissions too.
    public interface IChannelGuruData
    {
        List<Programme> GetProgrammes(SessionContext user);
        List<Channel> GetChannels(SessionContext user);
        List<ScheduleEntry> GetSchedules(SessionContext user);
        List<User> GetUsers(SessionContext user);
        User GetMyProfile(SessionContext user);
        void UpdateMyProfile(SessionContext user, string displayName, string email);

        void SaveProgramme(SessionContext user, Programme programme);
        void DeleteProgramme(SessionContext user, int id);
        void SaveChannel(SessionContext user, Channel channel);
        void DeleteChannel(SessionContext user, int id);
        void CreateAccount(SessionContext user, User account, string password);
        void UpdateAccount(SessionContext user, User account);
        void DisableAccount(SessionContext user, int id);
        void EnableAccount(SessionContext user, int id);
    }


    // Preview-only catalogue data. Authentication is supplied by the SQL service.
    public class DemoDataStore : IChannelGuruData
    {
        private readonly List<Programme> programmes = new List<Programme>();
        private readonly List<Channel> channels = new List<Channel>();
        private readonly List<ScheduleEntry> schedules = new List<ScheduleEntry>();
        private readonly List<User> users = new List<User>();
        private readonly Dictionary<int, string> passwordHashes = new Dictionary<int, string>();

        public DemoDataStore()
        {
            AddSampleData();
        }

        public DemoDataStore(string username, UserRole role) : this()
        {
            if (string.IsNullOrWhiteSpace(username))
            {
                throw new ArgumentException("An authenticated username is required.", nameof(username));
            }

            User? currentAccount = users.Find(account =>
                string.Equals(account.Username, username, StringComparison.OrdinalIgnoreCase));

            if (currentAccount == null)
            {
                int nextId = users.Count + 1;
                currentAccount = new User
                {
                    Id = nextId,
                    Username = username,
                    DisplayName = username,
                    Email = string.Empty,
                    Role = role,
                    Active = true,
                    LastLogin = "Current session"
                };
                users.Add(currentAccount);
            }
            else
            {
                currentAccount.Role = role;
                currentAccount.Active = true;
            }
        }

        private static int NextId(IEnumerable<int> currentIds)
        {
            if (!currentIds.Any())
            {
                return 1;
            }
            else
            {
                return currentIds.Max() + 1;
            }
        }

        public List<Programme> GetProgrammes(SessionContext user)
        {
            Permissions.Require(Permissions.CanView(user));
            return programmes.Select(Copy).ToList();
        }

        public List<Channel> GetChannels(SessionContext user)
        {
            Permissions.Require(Permissions.CanView(user));
            return channels.Select(Copy).ToList();
        }

        public List<ScheduleEntry> GetSchedules(SessionContext user)
        {
            Permissions.Require(Permissions.CanView(user));
            return schedules.Select(Copy).ToList();
        }

        public List<User> GetUsers(SessionContext user)
        {
            Permissions.Require(Permissions.CanManageUsers(user));
            return users.Select(Copy).ToList();
        }

        // Each user may retrieve and edit only the record matching their signed-in username.
        public User GetMyProfile(SessionContext user)
        {
            Permissions.Require(Permissions.CanView(user));
            User account = users.Find(a => String.Equals(a.Username, user.Username, StringComparison.OrdinalIgnoreCase));
            if (account == null || !account.Active) throw new ArgumentException("Current account could not be found.");
            return Copy(account);
        }

        public void UpdateMyProfile(SessionContext user, string displayName, string email)
        {
            Permissions.Require(Permissions.CanView(user));
            if (String.IsNullOrWhiteSpace(displayName) || displayName.Trim().Length > 80)
                throw new ArgumentException("Enter a display name of 1 to 80 characters.");
            if (String.IsNullOrWhiteSpace(email) || email.Length > 120 ||
                !System.Net.Mail.MailAddress.TryCreate(email.Trim(), out var address) ||
                !String.Equals(address.Address, email.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Enter a valid email address.");
            User account = users.Find(a => String.Equals(a.Username, user.Username, StringComparison.OrdinalIgnoreCase));
            if (account == null || !account.Active) throw new ArgumentException("Current account could not be found.");
            account.DisplayName = displayName.Trim();
            account.Email = email.Trim();
            user.UpdateDisplayName(account.DisplayName);
        }

        public void SaveProgramme(SessionContext user, Programme item)
        {
            Permissions.Require(Permissions.CanManageProgrammes(user));
            if (item == null || String.IsNullOrWhiteSpace(item.Title) || item.DurationMinutes <= 0 || item.DurationMinutes > 1440)
                throw new ArgumentException("Enter a title and a duration between 1 and 1440 minutes.");

            Programme existing = programmes.Find(p => p.Id == item.Id);
            if (existing == null)
            {
                item.Id = NextId(programmes.Select(item => item.Id));
                item.Title = item.Title.Trim();
                programmes.Add(Copy(item));
            }
            else
            {
                existing.Title = item.Title.Trim();
                existing.Description = item.Description;
                existing.Genre = item.Genre;
                existing.DurationMinutes = item.DurationMinutes;
                existing.Rating = item.Rating;
                existing.Status = item.Status;
            }
        }

        public void DeleteProgramme(SessionContext user, int id)
        {
            Permissions.Require(Permissions.CanManageProgrammes(user));
            if (schedules.Any(s => s.ProgrammeId == id))
                throw new ArgumentException("This programme is in the schedule. Remove its broadcasts first.");
            Programme found = programmes.Find(p => p.Id == id);
            if (found == null) throw new ArgumentException("Programme not found.");
            programmes.Remove(found);
        }

        public void SaveChannel(SessionContext user, Channel item)
        {
            Permissions.Require(Permissions.CanManageChannels(user));
            if (item == null || String.IsNullOrWhiteSpace(item.Name))
                throw new ArgumentException("Enter a channel name.");
            if (channels.Any(c => c.Id != item.Id && String.Equals(c.Name, item.Name.Trim(), StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("A channel with this name already exists.");
            Channel existing = channels.Find(c => c.Id == item.Id);
            if (existing == null)
            {
                item.Id = NextId(channels.Select(item => item.Id));
                channels.Add(Copy(item));
            }
            else
            {
                existing.Name = item.Name.Trim();
                existing.Type = item.Type;
                existing.ScheduleSource = item.ScheduleSource;
                existing.OnAir = item.OnAir;
            }
        }

        public void DeleteChannel(SessionContext user, int id)
        {
            Permissions.Require(Permissions.CanManageChannels(user));
            if (schedules.Any(s => s.ChannelId == id))
                throw new ArgumentException("This channel has scheduled broadcasts and cannot be deleted yet.");
            Channel found = channels.Find(c => c.Id == id);
            if (found == null) throw new ArgumentException("Channel not found.");
            channels.Remove(found);
        }

        public void CreateAccount(SessionContext user, User account, string password)
        {
            Permissions.Require(Permissions.CanManageUsers(user));
            ValidateAccount(account);
            if (String.IsNullOrEmpty(password) || password.Length < 8)
                throw new ArgumentException("The password must contain at least 8 characters.");
            if (users.Any(u => String.Equals(u.Username, account.Username, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("This username is already in use.");

            account.Id = NextId(users.Select(item => item.Id));
            account.Active = true;
            account.LastLogin = "Never";
            // Hash the password before storing it. Password is never kept in User.
            passwordHashes[account.Id] = HashPassword(password);
            users.Add(Copy(account));
        }

        public void UpdateAccount(SessionContext user, User account)
        {
            Permissions.Require(Permissions.CanManageUsers(user));
            ValidateAccount(account);
            User original = users.Find(u => u.Id == account.Id);
            if (original == null) throw new ArgumentException("Account not found.");
            if (users.Any(u => u.Id != account.Id && String.Equals(u.Username, account.Username, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("This username is already in use.");
            if (String.Equals(original.Username, user.Username, StringComparison.OrdinalIgnoreCase) &&
                (account.Role != original.Role || !String.Equals(account.Username, original.Username, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("You cannot change your own username or role while signed in.");
            original.Username = account.Username.Trim();
            original.DisplayName = account.DisplayName.Trim();
            original.Email = account.Email.Trim();
            original.Role = account.Role;
            // Password change belongs to the team's authentication service.
        }

        public void DisableAccount(SessionContext user, int id)
        {
            Permissions.Require(Permissions.CanManageUsers(user));
            User account = users.Find(u => u.Id == id);
            if (account == null) throw new ArgumentException("Account not found.");
            if (String.Equals(account.Username, user.Username, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("You cannot disable your current account.");
            account.Active = false;
        }

        public void EnableAccount(SessionContext user, int id)
        {
            Permissions.Require(Permissions.CanManageUsers(user));
            User account = users.Find(u => u.Id == id);
            if (account == null) throw new ArgumentException("Account not found.");
            account.Active = true;
        }

        private static void ValidateAccount(User account)
        {
            if (account == null || String.IsNullOrWhiteSpace(account.Username) ||
                String.IsNullOrWhiteSpace(account.DisplayName) || String.IsNullOrWhiteSpace(account.Email) ||
                account.Email.Length > 120 ||
                !System.Net.Mail.MailAddress.TryCreate(account.Email.Trim(), out var address) ||
                !string.Equals(address.Address, account.Email.Trim(), StringComparison.OrdinalIgnoreCase) ||
                !Enum.IsDefined(typeof(UserRole), account.Role))
                throw new ArgumentException("Enter a username, full name, valid email and supported role.");
        }

        private static string HashPassword(string password)
        {
            byte[] salt = RandomNumberGenerator.GetBytes(16);
            byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
                password, salt, 120000, HashAlgorithmName.SHA256, 32);
            return Convert.ToBase64String(salt) + ":" + Convert.ToBase64String(hash);
        }

        private static Programme Copy(Programme p)
        {
            return new Programme { Id = p.Id, Title = p.Title, Description = p.Description,
                Genre = p.Genre, DurationMinutes = p.DurationMinutes, Rating = p.Rating, Status = p.Status };
        }
        private static Channel Copy(Channel c)
        {
            return new Channel { Id = c.Id, Name = c.Name, Type = c.Type,
                ScheduleSource = c.ScheduleSource, OnAir = c.OnAir };
        }
        private static ScheduleEntry Copy(ScheduleEntry s)
        {
            return new ScheduleEntry { Id = s.Id, ProgrammeId = s.ProgrammeId,
                ChannelId = s.ChannelId, Start = s.Start, End = s.End };
        }
        private static User Copy(User a)
        {
            return new User { Id = a.Id, Username = a.Username, DisplayName = a.DisplayName,
                Email = a.Email, Role = a.Role, Active = a.Active, LastLogin = a.LastLogin };
        }

        private void AddSampleData()
        {
            // Fictional programmes/channels from the draft. Date adapts to the day of the demo.
            programmes.Add(new Programme { Id = 1, Title = "Coastlines", Genre = "Documentary", DurationMinutes = 90, Rating = "PG", Status = "Scheduled", Description = "A journey through remarkable coasts and their communities." });
            programmes.Add(new Programme { Id = 2, Title = "The Daily Brief", Genre = "News", DurationMinutes = 30, Rating = "U", Status = "Scheduled", Description = "The latest national and international news." });
            programmes.Add(new Programme { Id = 3, Title = "Home Comforts", Genre = "Lifestyle", DurationMinutes = 30, Rating = "U", Status = "Ready", Description = "Simple ideas for better living." });
            programmes.Add(new Programme { Id = 4, Title = "Live at the Arena", Genre = "Music", DurationMinutes = 90, Rating = "12", Status = "Acquired", Description = "Live concert highlights." });
            programmes.Add(new Programme { Id = 5, Title = "Ocean Life", Genre = "Documentary", DurationMinutes = 60, Rating = "U", Status = "Scheduled", Description = "Discover creatures of the sea." });
            programmes.Add(new Programme { Id = 6, Title = "Cooking Today", Genre = "Lifestyle", DurationMinutes = 60, Rating = "U", Status = "Ready", Description = "Home cooking and seasonal recipes." });
            programmes.Add(new Programme { Id = 7, Title = "Kids Zone", Genre = "Children", DurationMinutes = 30, Rating = "U", Status = "Scheduled", Description = "Fun educational activities for young viewers." });
            programmes.Add(new Programme { Id = 8, Title = "Premier League Preview", Genre = "Sport", DurationMinutes = 60, Rating = "U", Status = "Scheduled", Description = "Preview of this week's matches." });
            programmes.Add(new Programme { Id = 9, Title = "Morning Live", Genre = "News", DurationMinutes = 180, Rating = "U", Status = "Scheduled", Description = "Morning discussion and headlines." });
            programmes.Add(new Programme { Id = 10, Title = "Wild Earth", Genre = "Documentary", DurationMinutes = 120, Rating = "U", Status = "Scheduled", Description = "Stories from wildlife habitats." });
            programmes.Add(new Programme { Id = 11, Title = "Classic TV", Genre = "Entertainment", DurationMinutes = 120, Rating = "U", Status = "Scheduled", Description = "Classic television favourites." });
            programmes.Add(new Programme { Id = 12, Title = "Engineering Africa", Genre = "Documentary", DurationMinutes = 120, Rating = "PG", Status = "Scheduled", Description = "Engineering projects across Africa." });

            channels.Add(new Channel { Id = 1, Name = "Aurora One", Type = "General Entertainment", ScheduleSource = "Internal", OnAir = true });
            channels.Add(new Channel { Id = 2, Name = "Riverton Two", Type = "Lifestyle", ScheduleSource = "Internal", OnAir = true });
            channels.Add(new Channel { Id = 3, Name = "Horizon Three", Type = "Documentary", ScheduleSource = "Internal", OnAir = true });
            channels.Add(new Channel { Id = 4, Name = "Metro Four", Type = "Factual", ScheduleSource = "Internal", OnAir = true });
            channels.Add(new Channel { Id = 5, Name = "Discovery Five", Type = "Documentary", ScheduleSource = "External (Partner)", OnAir = true });
            channels.Add(new Channel { Id = 6, Name = "Kids Six", Type = "Children", ScheduleSource = "Internal", OnAir = true });
            channels.Add(new Channel { Id = 7, Name = "News Seven", Type = "News", ScheduleSource = "Internal", OnAir = true });
            channels.Add(new Channel { Id = 8, Name = "Sport Eight", Type = "Sport", ScheduleSource = "External (Partner)", OnAir = true });

            DateTime d = DateTime.Today;
            AddBroadcast(1, 9, 1, d.AddHours(6), d.AddHours(9));
            AddBroadcast(2, 2, 1, d.AddHours(9), d.AddHours(9.5));
            AddBroadcast(3, 1, 1, d.AddHours(10.5), d.AddHours(12));
            AddBroadcast(4, 11, 2, d.AddHours(6.5), d.AddHours(8.5));
            AddBroadcast(5, 3, 2, d.AddHours(8.5), d.AddHours(9));
            AddBroadcast(6, 6, 2, d.AddHours(10), d.AddHours(11));
            AddBroadcast(7, 10, 3, d.AddHours(7), d.AddHours(9));
            AddBroadcast(8, 5, 3, d.AddHours(9), d.AddHours(10));
            AddBroadcast(9, 2, 4, d.AddHours(6), d.AddHours(6.5));
            AddBroadcast(10, 8, 4, d.AddHours(9), d.AddHours(10));
            AddBroadcast(11, 12, 5, d.AddHours(6), d.AddHours(8));
            AddBroadcast(12, 1, 5, d.AddHours(10), d.AddHours(11.5));
            AddBroadcast(13, 7, 6, d.AddHours(7), d.AddHours(7.5));
            AddBroadcast(14, 8, 8, d.AddHours(8), d.AddHours(9));

            users.Add(new User { Id = 1, Username = "demo.admin", DisplayName = "ChannelGuru Admin", Email = "admin@example.com", Role = UserRole.Admin, Active = true, LastLogin = "Today" });
            users.Add(new User { Id = 2, Username = "jordan.davies", DisplayName = "Jordan Davies", Email = "jordan.davies@example.com", Role = UserRole.Scheduler, Active = true, LastLogin = "Today" });
            users.Add(new User { Id = 3, Username = "sam.patel", DisplayName = "Sam Patel", Email = "sam.patel@example.com", Role = UserRole.Admin, Active = true, LastLogin = "Today" });
            users.Add(new User { Id = 4, Username = "riya.ghoorah", DisplayName = "Riya Ghoorah", Email = "riya.ghoorah@example.com", Role = UserRole.Viewer, Active = true, LastLogin = "Yesterday" });
            users.Add(new User { Id = 5, Username = "chris.lee", DisplayName = "Chris Lee", Email = "chris.lee@example.com", Role = UserRole.Viewer, Active = false, LastLogin = "Never" });
            users.Add(new User { Id = 6, Username = "demo.viewer", DisplayName = "Demo Viewer", Email = "viewer@example.com", Role = UserRole.Viewer, Active = true, LastLogin = "Today" });
            // These demo profiles do not support login: no password is seeded for them.
        }

        private void AddBroadcast(int id, int programme, int channel, DateTime start, DateTime end)
        {
            schedules.Add(new ScheduleEntry { Id = id, ProgrammeId = programme,
                ChannelId = channel, Start = start, End = end });
        }
    }

}

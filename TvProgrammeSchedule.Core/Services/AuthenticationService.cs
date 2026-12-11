using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;

namespace TvProgrammeSchedulingSystem.Services
{
    // Signs users in and out, remembers who is signed in and times out a username after too many wrong passwords.
    public class AuthenticationService
    {
        // After this many wrong passwords in a row, the username is timed out
        public const int MaxFailedAttempts = 3;

        // How long a timed-out username must wait before trying again
        public static readonly TimeSpan LockoutDuration = TimeSpan.FromSeconds(30);

        // The failed-attempt record for one username.
        private sealed class LoginAttempts
        {
            public int FailedCount;
            public DateTime LockedUntil;
        }

        // Where user accounts are read from.
        private readonly IUserRepository userRepository;

        // Gives the current time. Tests pass their own clock so they do not have to wait 30 seconds.
        private readonly Func<DateTime> clock;

        // Failed attempts per username, ignoring upper and lower case
        private readonly Dictionary<string, LoginAttempts> attempts =
            new Dictionary<string, LoginAttempts>(StringComparer.OrdinalIgnoreCase);

        // Login runs on a background thread, so the attempts dictionary is locked
        private readonly object attemptsGate = new object();

        // The user who is signed in now, or null when nobody is.
        public User? CurrentUser { get; private set; }

        // The repository is passed in, for example:
        //   new AuthenticationService(new UserRepository(options))
        public AuthenticationService(IUserRepository repository)
            : this(repository, () => DateTime.UtcNow)
        {
        }

        // Creates the service with a custom clock. Tests use this so they do not have to wait 30 seconds.
        public AuthenticationService(IUserRepository repository, Func<DateTime> clock)
        {
            if (repository == null)
            {
                throw new ArgumentNullException(nameof(repository));
            }

            if (clock == null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            userRepository = repository;
            this.clock = clock;
        }

        // Signs in with a username and password. Returns true on success. Returns false for a wrong password, an
        // unknown or disabled account, or a username that is timed out.
        public bool Login(string username, string password)
        {
            // Clear any previous authenticated user.
            CurrentUser = null;

            if (string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(password))
            {
                return false;
            }

            string trimmedUsername = username.Trim();

            // A timed-out username is refused without checking the password,
            // so even the correct password does not work until the time is up
            if (GetLockoutRemaining(trimmedUsername) > TimeSpan.Zero)
            {
                return false;
            }

            User? user = userRepository.GetByUsername(trimmedUsername);

            if (user == null)
            {
                RecordFailedAttempt(trimmedUsername);
                return false;
            }

            bool passwordMatches = PasswordHasher.VerifyPassword(
                password,
                user.PasswordHash);

            if (!passwordMatches)
            {
                RecordFailedAttempt(trimmedUsername);
                return false;
            }

            ClearFailedAttempts(trimmedUsername);
            CurrentUser = user;
            return true;
        }

        // How long this username must still wait. Zero means it can try now.
        public TimeSpan GetLockoutRemaining(string username)
        {
            if (string.IsNullOrWhiteSpace(username))
            {
                return TimeSpan.Zero;
            }

            lock (attemptsGate)
            {
                if (!attempts.TryGetValue(username.Trim(), out LoginAttempts? entry))
                {
                    return TimeSpan.Zero;
                }

                TimeSpan remaining = entry.LockedUntil - clock();
                if (remaining <= TimeSpan.Zero)
                {
                    return TimeSpan.Zero;
                }

                return remaining;
            }
        }

        // How many more wrong passwords this username can enter before it is timed out
        public int GetAttemptsLeft(string username)
        {
            if (string.IsNullOrWhiteSpace(username))
            {
                return MaxFailedAttempts;
            }

            lock (attemptsGate)
            {
                if (!attempts.TryGetValue(username.Trim(), out LoginAttempts? entry))
                {
                    return MaxFailedAttempts;
                }

                return MaxFailedAttempts - entry.FailedCount;
            }
        }

        // Counts one wrong password for the username. After the maximum, starts the timeout.
        // Mutual exclusion with the lock statement is adapted.
        // Adapted so the background sign-in thread and the screen thread never change the attempts dictionary at the
        // same moment.
        private void RecordFailedAttempt(string username)
        {
            lock (attemptsGate)
            {
                if (!attempts.TryGetValue(username, out LoginAttempts? entry))
                {
                    entry = new LoginAttempts();
                    attempts[username] = entry;
                }

                entry.FailedCount++;

                if (entry.FailedCount >= MaxFailedAttempts)
                {
                    // Start the timeout and give a fresh set of attempts once it ends
                    entry.LockedUntil = clock() + LockoutDuration;
                    entry.FailedCount = 0;
                }
            }
        }

        // Forgets the failed attempts for the username after a successful sign-in.
        private void ClearFailedAttempts(string username)
        {
            lock (attemptsGate)
            {
                attempts.Remove(username);
            }
        }

        // Signs the current user out.
        public void Logout()
        {
            CurrentUser = null;
        }

        // Returns true when someone is signed in and has exactly this role.
        public bool HasRole(UserRole requiredRole)
        {
            return CurrentUser != null &&
                   CurrentUser.HasRole(requiredRole);
        }
    }
}

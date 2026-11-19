using TvProgrammeSchedulingSystem.Data;
using TvProgrammeSchedulingSystem.Models;
using TvProgrammeSchedulingSystem.Security;

namespace TvProgrammeSchedulingSystem.Services
{
    public class AuthenticationService
    {
        private readonly IUserRepository userRepository;

        public User? CurrentUser { get; private set; }

        // The repository is passed in, for example:
        //   new AuthenticationService(new UserRepository(options))
        public AuthenticationService(IUserRepository repository)
        {
            if (repository == null)
            {
                throw new ArgumentNullException(nameof(repository));
            }

            userRepository = repository;
        }

        public bool Login(string username, string password)
        {
            // Clear any previous authenticated user.
            CurrentUser = null;

            if (string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(password))
            {
                return false;
            }

            User? user =
                userRepository.GetByUsername(username.Trim());

            if (user == null)
            {
                return false;
            }

            bool passwordMatches = PasswordHasher.VerifyPassword(
                password,
                user.PasswordHash);

            if (!passwordMatches)
            {
                return false;
            }

            CurrentUser = user;
            return true;
        }

        public void Logout()
        {
            CurrentUser = null;
        }

        public bool HasRole(UserRole requiredRole)
        {
            return CurrentUser != null &&
                   CurrentUser.HasRole(requiredRole);
        }
    }
}
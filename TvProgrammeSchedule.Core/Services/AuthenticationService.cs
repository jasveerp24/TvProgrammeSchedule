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
            throw new NotImplementedException();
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
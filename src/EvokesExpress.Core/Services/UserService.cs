using System;
using System.Linq;
using System.Text.RegularExpressions;
using EvokesExpress.Core.Data;
using EvokesExpress.Core.Entities;

namespace EvokesExpress.Core.Services
{
    public class UserService
    {
        private static readonly string DummyHash = PasswordHasher.Hash("not-a-real-password");
        private readonly EvokesExpressContext _db;

        public UserService(EvokesExpressContext db) { _db = db; }

        /// <summary>Creates the first administrator. Works only while there are no users.</summary>
        public User CreateFirstAdministrator(string username, string fullName, string password)
        {
            if (_db.Users.Any()) { throw new BusinessException("The system is already set up."); }
            return Add(null, username, fullName, UserLevels.Administrator, password, false);
        }

        public User Create(User actor, string username, string fullName, string role, string firstPassword)
        {
            UserLevels.Demand(actor, Permission.ManageUsers);
            return Add(actor.Id, username, fullName, role, firstPassword, true);
        }

        private User Add(int? actorId, string username, string fullName, string role, string password, bool mustChange)
        {
            username = (username ?? "").Trim().ToLowerInvariant();
            fullName = (fullName ?? "").Trim();
            if (!Regex.IsMatch(username, @"\A(?=.{3,50}\z)[a-z0-9._+-]+(@[a-z0-9-]+(\.[a-z0-9-]+)+)?\z")) { throw new BusinessException("Use an email address, or 3 to 50 letters or numbers, as the username."); }
            if (fullName.Length == 0 || fullName.Length > 120) { throw new BusinessException("Enter the full name."); }
            if (!_db.UserLevels.Any(l => l.Name == role)) { throw new BusinessException("Choose a user level."); }
            CheckStrength(password);
            if (_db.Users.Any(u => u.Username == username)) { throw new BusinessException("That username is taken."); }
            var user = new User
            {
                Username = username, FullName = fullName, Role = role, Level = _db.UserLevels.Single(l => l.Name == role), PasswordHash = PasswordHasher.Hash(password),
                SecurityStamp = NewStamp(), MustChangePassword = mustChange, IsActive = true, CreatedAt = Clock.Now
            };
            _db.Users.Add(user);
            _db.Audit(actorId, "user.create", username + ", " + role);
            _db.SaveChanges();
            return user;
        }

        /// <summary>Five failures for a username, or twenty from one address, block sign-in for 15 minutes.</summary>
        public User SignIn(string username, string password, string ipAddress)
        {
            username = (username ?? "").Trim().ToLowerInvariant();
            if (username.Length > 50) { username = username.Substring(0, 50); }
            ipAddress = ipAddress ?? "";
            var since = DateTime.UtcNow.AddMinutes(-15);
            var tooMany = _db.LoginAttempts.Count(a => a.Username == username && a.AttemptedAtUtc > since) >= 5
                || _db.LoginAttempts.Count(a => a.IpAddress == ipAddress && a.AttemptedAtUtc > since) >= 20;
            if (tooMany) { throw new BusinessException("Too many attempts. Try again in 15 minutes."); }

            var user = _db.Users.SingleOrDefault(u => u.Username == username && u.IsActive);
            // Always check a hash, so the response time does not reveal which usernames exist.
            var matches = PasswordHasher.Verify(password, user == null ? DummyHash : user.PasswordHash);
            if (user == null || !matches)
            {
                _db.LoginAttempts.Add(new LoginAttempt { Username = username, IpAddress = ipAddress, AttemptedAtUtc = DateTime.UtcNow });
                _db.SaveChanges();
                throw new BusinessException("Wrong username or password.");
            }
            _db.LoginAttempts.RemoveRange(_db.LoginAttempts.Where(a => a.Username == username));
            _db.Audit(user.Id, "login", ipAddress);
            _db.SaveChanges();
            return user;
        }

        public void ChangePassword(User user, string current, string replacement)
        {
            if (!PasswordHasher.Verify(current, user.PasswordHash)) { throw new BusinessException("Your current password is wrong."); }
            if (current == replacement) { throw new BusinessException("Choose a different password."); }
            CheckStrength(replacement);
            user.PasswordHash = PasswordHasher.Hash(replacement);
            user.SecurityStamp = NewStamp();
            user.MustChangePassword = false;
            _db.Audit(user.Id, "password.change", null);
            _db.SaveChanges();
        }

        /// <summary>Changes a user's details. A new first password is optional, and signs them out everywhere.</summary>
        public void Update(User actor, int userId, string fullName, string role, int? branchId, int? staffId, string newPassword)
        {
            UserLevels.Demand(actor, Permission.ManageUsers);
            var user = _db.Users.Find(userId);
            if (user == null) { throw new BusinessException("User not found."); }
            fullName = (fullName ?? "").Trim();
            if (fullName.Length == 0 || fullName.Length > 120) { throw new BusinessException("Enter the full name."); }
            if (!_db.UserLevels.Any(l => l.Name == role)) { throw new BusinessException("Choose a user level."); }
            if (actor.Id == userId && role != user.Role) { throw new BusinessException("You cannot change your own user level."); }
            if (actor.Id == userId && !string.IsNullOrEmpty(newPassword)) { throw new BusinessException("Use Change password for your own password."); }
            if (branchId != user.BranchId && branchId.HasValue && !_db.Branches.Any(b => b.Id == branchId && b.IsActive)) { throw new BusinessException("Choose a branch from the list."); }
            if (staffId != user.StaffId && staffId.HasValue && !_db.StaffMembers.Any(s => s.Id == staffId && s.IsActive)) { throw new BusinessException("Choose a staff member from the list."); }
            if (!string.IsNullOrEmpty(newPassword)) { CheckStrength(newPassword); }

            var detail = user.Username + (role != user.Role ? ", " + user.Role + " to " + role : "");
            if (!string.IsNullOrEmpty(newPassword))
            {
                user.PasswordHash = PasswordHasher.Hash(newPassword);
                user.MustChangePassword = true;
                detail += ", new first password";
            }
            if (role != user.Role || !string.IsNullOrEmpty(newPassword)) { user.SecurityStamp = NewStamp(); }
            user.FullName = fullName;
            user.Role = role;
            user.BranchId = branchId;
            user.StaffId = staffId;
            _db.Audit(actor.Id, "user.edit", detail);
            _db.SaveChanges();
        }

        public void SetActive(User actor, int userId, bool active)
        {
            UserLevels.Demand(actor, Permission.ManageUsers);
            if (actor.Id == userId) { throw new BusinessException("You cannot switch off your own account."); }
            var user = _db.Users.Find(userId);
            if (user == null) { throw new BusinessException("User not found."); }
            user.IsActive = active;
            user.SecurityStamp = NewStamp();
            _db.Audit(actor.Id, active ? "user.activate" : "user.deactivate", user.Username);
            _db.SaveChanges();
        }

        private static void CheckStrength(string password)
        {
            if (password == null || password.Length < 10 || password.Length > 128 || !password.Any(char.IsLetter) || !password.Any(char.IsDigit))
            {
                throw new BusinessException("Use at least 10 characters, with letters and numbers.");
            }
        }

        private static string NewStamp() { return Guid.NewGuid().ToString("N"); }
    }
}

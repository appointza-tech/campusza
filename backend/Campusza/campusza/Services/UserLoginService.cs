using Campusza.Models.Campusza;
using Campusza.Utils;

namespace Campusza.Services.Campusza
{
    public class UserLoginService
    {
        private readonly IDbProvider dbprovider;
        private readonly CustomCryptography cryptography;
        private readonly ISchoolMessageProvider messages;
        private readonly CampuszaCache? cache;

        public UserLoginService(IDbProvider dbprovider, CustomCryptography cryptography, ISchoolMessageProvider messages, CampuszaCache? cache = null)
        {
            this.dbprovider = dbprovider;
            this.cryptography = cryptography;
            this.messages = messages;
            this.cache = cache;
        }

        public async Task<UserLoginRes> Login(UserLoginReq req)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.email) || string.IsNullOrWhiteSpace(req.password))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Email and password are required.");

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();

                var user = await GetUserByEmail(db, req.email.Trim());
                if (user == null)
                    throw new AppException(AppException.ErrorCodes.InvalidCredential, "Invalid email or password.");

                string passwordHash = cryptography.CalculateSHA256Hash(req.password);
                if (!string.Equals(user.passwordHash, passwordHash, StringComparison.OrdinalIgnoreCase))
                    throw new AppException(AppException.ErrorCodes.InvalidCredential, "Invalid email or password.");

                if (!string.Equals(user.status, "active", StringComparison.OrdinalIgnoreCase))
                    throw new AppException(AppException.ErrorCodes.InvalidCredential, "User is not active.");

                if (user.passwordSetupRequired)
                    throw new AppException(AppException.ErrorCodes.InvalidCredential, "Complete account setup using the link sent to your email before signing in.");

                var org = await GetOrganization(db, user.organizationId);

                string staffId = await ResolveStaffIdForLoginAsync(db, user);

                var effectiveRole = await ResolveEffectiveLoginRoleAsync(db, user, staffId);
                cache?.InvalidateAuthUser(user.id);

                var loginRes = new UserLoginRes
                {
                    userId = user.id,
                    email = user.email,
                    role = effectiveRole,
                    organizationId = user.organizationId,
                    organizationName = org?.Name ?? "",
                    organizationSlug = org?.Slug ?? "",
                    staffId = staffId,
                    isfactory = user.isFactory,
                    displayname = OwnerDisplayName(user.username, user.email),
                };
                await AttachStaffCard(db, loginRes);
                return loginRes;
            }
        }

        public async Task<UserMobileCheckRes> CheckMobile(UserMobileCheckReq? req)
        {
            string mobile = StudentUserService.NormalizeMobile(req?.mobile ?? "");
            if (mobile.Length < 8)
                return new UserMobileCheckRes { status = "none" };

            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            var user = await GetStudentUserByMobile(db, mobile, req?.organizationid?.Trim() ?? "");
            if (user == null || !string.Equals(user.status, "active", StringComparison.OrdinalIgnoreCase))
                return new UserMobileCheckRes { status = "none" };

            var stillUsingDob = await IsStudentPasswordStillDobAsync(db, user);
            return new UserMobileCheckRes
            {
                status = stillUsingDob ? "dob_required" : "pin_required",
            };
        }

        public async Task<UserLoginRes> LoginWithMobile(UserMobileLoginReq req)
        {
            if (req == null)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Mobile number and password are required.");
            string mobile = StudentUserService.NormalizeMobile(req.mobile);
            if (string.IsNullOrWhiteSpace(mobile) || string.IsNullOrWhiteSpace(req.password))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Mobile number and password are required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            var user = await GetStudentUserByMobile(db, mobile, req.organizationid?.Trim());
            if (user == null)
                throw new AppException(AppException.ErrorCodes.InvalidCredential, "We couldn't find a student with this mobile number.");

            string rawHash = cryptography.CalculateSHA256Hash(req.password.Trim());
            bool dobShaped = StudentUserService.TryNormalizeDobPassword(req.password, out string dobPassword);
            string dobHash = dobShaped ? cryptography.CalculateSHA256Hash(dobPassword) : "";
            bool matchedSecret = string.Equals(user.passwordHash, rawHash, StringComparison.OrdinalIgnoreCase);
            bool matchedDob = !string.IsNullOrEmpty(dobHash) && string.Equals(user.passwordHash, dobHash, StringComparison.OrdinalIgnoreCase);
            if (!matchedSecret && !matchedDob)
            {
                var stillUsingDob = await IsStudentPasswordStillDobAsync(db, user);
                if (dobShaped && !stillUsingDob)
                {
                    throw new AppException(AppException.ErrorCodes.InvalidCredential,
                        "You already set a PIN. Switch to PIN and enter your 4 to 6 digit PIN.");
                }
                if (!dobShaped && stillUsingDob)
                {
                    throw new AppException(AppException.ErrorCodes.InvalidCredential,
                        "First time signing in? Use your date of birth (dd/mm/yyyy).");
                }
                throw new AppException(AppException.ErrorCodes.InvalidCredential,
                    dobShaped
                        ? "That date of birth does not match this mobile number."
                        : "That PIN or password does not match this mobile number.");
            }

            if (!string.Equals(user.status, "active", StringComparison.OrdinalIgnoreCase))
                throw new AppException(AppException.ErrorCodes.InvalidCredential, "User is not active.");

            var org = await GetOrganization(db, user.organizationId);

            var result = new UserLoginRes
            {
                userId = user.id,
                email = user.email,
                role = user.role,
                organizationId = user.organizationId,
                organizationName = org?.Name ?? "",
                organizationSlug = org?.Slug ?? "",
                studentId = user.profileId,
                mobile = mobile,
                mustchoosesecret = matchedDob || user.passwordSetupRequired,
                passwordsetuprequired = user.passwordSetupRequired
            };
            await AttachStudentCard(db, result);
            return result;
        }

        public async Task SetFamilySecret(FamilySecretReq req)
        {
            string pin = (req.pin ?? "").Trim();
            string password = (req.password ?? "").Trim();
            string secret;
            bool pinChosen = pin.Length >= 4 && pin.Length <= 6 && pin.All(char.IsDigit);
            if (pinChosen)
                secret = pin;
            else if (password.Length >= 8)
                secret = password;
            else
                throw new AppException(AppException.ErrorCodes.BadRequest, "Choose a 4 to 6 digit PIN, or a password with at least 8 letters.");
            if (!pinChosen && StudentUserService.TryNormalizeDobPassword(secret, out _))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Do not use the date of birth.");
            if (string.IsNullOrWhiteSpace(req.userId))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Sign in again, then choose a PIN.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var cmd = db.GetCommand(@"
                UPDATE users
                SET password_hash = @password_hash, password_setup_required = false, updated_at = @updated_at
                WHERE id = @id AND is_active = true");
            db.AddParameter(cmd, "password_hash", DbTypes.Types.String).Value = cryptography.CalculateSHA256Hash(secret);
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = req.userId.Trim();
            if (await db.ExecuteNonQuery(cmd) == 0)
                throw new AppException(AppException.ErrorCodes.BadRequest, "That login was not found.");
            cache?.InvalidateAuthUser(req.userId);
        }

        private static readonly HashSet<string> TrivialPins = new()
        {
            "0000", "1111", "1234", "2222", "3333", "4444", "5555", "6666", "7777", "8888", "9999", "1212"
        };

        /// <summary>
        /// Student changes their own PIN. The account is found from the sign-in mobile (the same
        /// identity used to sign in) and the current PIN must match, so nobody can change another
        /// student's PIN by sending an id.
        /// </summary>
        public async Task ChangePin(ChangePinReq? req)
        {
            if (req == null)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Enter your current PIN and a new PIN.");
            var mobile = StudentUserService.NormalizeMobile(req.mobile ?? "");
            var currentPin = (req.currentPin ?? "").Trim();
            var newPin = (req.newPin ?? "").Trim();
            if (string.IsNullOrWhiteSpace(mobile))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Sign in again, then change your PIN.");
            if (string.IsNullOrWhiteSpace(currentPin))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Enter your current PIN.");
            if (newPin.Length < 4 || newPin.Length > 6 || !newPin.All(char.IsDigit))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Your new PIN must be 4 to 6 digits.");
            if (TrivialPins.Contains(newPin) || newPin.Distinct().Count() == 1)
                throw new AppException(AppException.ErrorCodes.BadRequest, "That PIN is too easy. Avoid codes like 1234, 0000 or 1111.");
            if (newPin == currentPin)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Choose a PIN that is different from your current one.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var user = await GetStudentUserByMobile(db, mobile, req.organizationid?.Trim() ?? "");
            if (user == null || !string.Equals(user.status, "active", StringComparison.OrdinalIgnoreCase))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Sign in again, then change your PIN.");

            var currentHash = cryptography.CalculateSHA256Hash(currentPin);
            bool matches = string.Equals(user.passwordHash, currentHash, StringComparison.OrdinalIgnoreCase);
            if (!matches && StudentUserService.TryNormalizeDobPassword(currentPin, out var dobPassword))
                matches = string.Equals(user.passwordHash, cryptography.CalculateSHA256Hash(dobPassword), StringComparison.OrdinalIgnoreCase);
            if (!matches)
                throw new AppException(AppException.ErrorCodes.InvalidCredential, "Your current PIN is not right.");

            var cmd = db.GetCommand(@"
                UPDATE users
                SET password_hash = @password_hash, password_setup_required = false, updated_at = @updated_at
                WHERE id = @id AND is_active = true");
            db.AddParameter(cmd, "password_hash", DbTypes.Types.String).Value = cryptography.CalculateSHA256Hash(newPin);
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = user.id;
            if (await db.ExecuteNonQuery(cmd) == 0)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Could not save your new PIN. Try again.");
            cache?.InvalidateAuthUser(user.id);
        }

        public async Task SendFamilyCode(FamilySecretReq req)
        {
            if (!messages.DeliversMessages)
                throw new AppException(AppException.ErrorCodes.BadRequest, "Text messages are turned off. Choose a PIN.");
            if (string.IsNullOrWhiteSpace(req.userId))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Sign in again, then ask for a code.");
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var user = await GetUserById(db, req.userId.Trim());
            if (user == null)
                throw new AppException(AppException.ErrorCodes.BadRequest, "That login was not found.");
            var phoneCmd = db.GetCommand("SELECT COALESCE(mobile, '') FROM users WHERE id = @id");
            db.AddParameter(phoneCmd, "id", DbTypes.Types.String).Value = user.id;
            string phone = "";
            using (var reader = await db.Execute(phoneCmd))
            {
                if (await reader.ReadAsync())
                    phone = reader[0]?.ToString() ?? "";
            }
            var code = Random.Shared.Next(100000, 999999).ToString();
            await messages.SendAsync(new SchoolMessage
            {
                OrganizationId = user.organizationId,
                Channel = "sms",
                To = phone,
                Body = "Your Campusza code is " + code + ".",
            });
            var insert = db.GetCommand(@"
                INSERT INTO auth_verification_challenges (
                    id, user_id, organization_id, email, purpose, secret_hash, expires_at, attempt_count, created_at, created_ip
                ) VALUES (
                    @id, @user_id, @organization_id, @email, 'family_otp', @secret_hash, @expires_at, 0, @created_at, ''
                )");
            db.AddParameter(insert, "id", DbTypes.Types.String).Value = Guid.NewGuid().ToString();
            db.AddParameter(insert, "user_id", DbTypes.Types.String).Value = user.id;
            db.AddParameter(insert, "organization_id", DbTypes.Types.String).Value = user.organizationId;
            db.AddParameter(insert, "email", DbTypes.Types.String).Value = user.email ?? "";
            db.AddParameter(insert, "secret_hash", DbTypes.Types.String).Value = cryptography.CalculateSHA256Hash(code);
            db.AddParameter(insert, "expires_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow.AddMinutes(10);
            db.AddParameter(insert, "created_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(insert);
        }

        public async Task ConfirmFamilyCode(FamilySecretReq req)
        {
            string code = (req.pin ?? "").Trim();
            if (code.Length != 6 || !code.All(char.IsDigit))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Enter the 6 digit code.");
            if (string.IsNullOrWhiteSpace(req.userId))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Sign in again, then enter the code.");
            using IDb db = await dbprovider.GetDb();
            await db.Connect();
            var cmd = db.GetCommand(@"
                SELECT id FROM auth_verification_challenges
                WHERE user_id = @user_id AND purpose = 'family_otp' AND consumed_at IS NULL AND expires_at > @now
                  AND secret_hash = @secret_hash
                ORDER BY created_at DESC LIMIT 1");
            db.AddParameter(cmd, "user_id", DbTypes.Types.String).Value = req.userId.Trim();
            db.AddParameter(cmd, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "secret_hash", DbTypes.Types.String).Value = cryptography.CalculateSHA256Hash(code);
            string challengeId = "";
            using (var reader = await db.Execute(cmd))
            {
                if (await reader.ReadAsync())
                    challengeId = reader["id"]?.ToString() ?? "";
            }
            if (challengeId == "")
                throw new AppException(AppException.ErrorCodes.BadRequest, "That code is not right or it has expired.");
            var done = db.GetCommand("UPDATE auth_verification_challenges SET consumed_at = @now WHERE id = @id");
            db.AddParameter(done, "now", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(done, "id", DbTypes.Types.String).Value = challengeId;
            await db.ExecuteNonQuery(done);
            await SetFamilySecret(new FamilySecretReq { userId = req.userId, pin = code });
        }

        private static async Task AttachStaffCard(IDb db, UserLoginRes res)
        {
            if (string.IsNullOrWhiteSpace(res.staffId)) return;
            var cmd = db.GetCommand(@"
                SELECT full_name, first_name, last_name, phone, photo_url
                FROM staff
                WHERE id = @id
                LIMIT 1");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = res.staffId.Trim();
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync()) return;
            string full = reader["full_name"]?.ToString() ?? "";
            string first = reader["first_name"]?.ToString() ?? "";
            string last = reader["last_name"]?.ToString() ?? "";
            var resolvedName = string.IsNullOrWhiteSpace(full) ? $"{first} {last}".Trim() : full.Trim();
            if (!string.IsNullOrWhiteSpace(resolvedName))
                res.displayname = resolvedName;
            res.phone = reader["phone"]?.ToString() ?? "";
            res.photourl = reader["photo_url"]?.ToString() ?? "";
        }

        private static async Task AttachStudentCard(IDb db, UserLoginRes res)
        {
            if (string.IsNullOrWhiteSpace(res.studentId)) return;
            var cmd = db.GetCommand(@"
                SELECT full_name, first_name, last_name, class_name, roll_number, photo_url
                FROM students
                WHERE id = @id
                LIMIT 1");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = res.studentId.Trim();
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync()) return;
            string full = reader["full_name"]?.ToString() ?? "";
            string first = reader["first_name"]?.ToString() ?? "";
            string last = reader["last_name"]?.ToString() ?? "";
            res.displayname = string.IsNullOrWhiteSpace(full) ? $"{first} {last}".Trim() : full.Trim();
            res.classname = reader["class_name"]?.ToString() ?? "";
            res.rollnumber = reader["roll_number"] == DBNull.Value ? "" : reader["roll_number"]?.ToString() ?? "";
            res.photourl = reader["photo_url"]?.ToString() ?? "";
        }

        public async Task<UserLoginRes> UpdateProfile(UserProfileUpdateReq req)
        {
            if (string.IsNullOrWhiteSpace(req.userId))
                throw new AppException(AppException.ErrorCodes.BadRequest, "User id is required.");
            bool skipCurrent = false;

            using (IDb db = await dbprovider.GetDb())
            {
                await db.Connect();

                var user = await GetUserById(db, req.userId.Trim());
                if (user == null)
                    throw new AppException(AppException.ErrorCodes.UserNotFound, "User not found.");

                var wantsCredentialChange =
                    (!string.IsNullOrWhiteSpace(req.newEmail) && !req.newEmail.Trim().Equals(user.email, StringComparison.OrdinalIgnoreCase))
                    || !string.IsNullOrWhiteSpace(req.newPassword);

                skipCurrent = user.passwordSetupRequired;
                if (!skipCurrent && wantsCredentialChange)
                {
                    if (string.IsNullOrWhiteSpace(req.currentPassword))
                        throw new AppException(AppException.ErrorCodes.BadRequest, "Current password is required.");
                    string currentHash = cryptography.CalculateSHA256Hash(req.currentPassword);
                    if (!string.Equals(user.passwordHash, currentHash, StringComparison.OrdinalIgnoreCase))
                        throw new AppException(AppException.ErrorCodes.InvalidCredential, "Current password is incorrect.");
                }

                string targetEmail = user.email;
                if (!string.IsNullOrWhiteSpace(req.newEmail)
                    && !req.newEmail.Trim().Equals(user.email, StringComparison.OrdinalIgnoreCase))
                {
                    if (string.Equals(user.role, "staff", StringComparison.OrdinalIgnoreCase))
                        throw new AppException(AppException.ErrorCodes.BadRequest, "Only your admin can change your sign-in email.");
                    targetEmail = req.newEmail.Trim();
                    if (targetEmail.Length < 3 || targetEmail.IndexOf('@') < 1)
                        throw new AppException(AppException.ErrorCodes.BadRequest, "Enter a valid email address.");
                    if (await EmailTakenByAnotherUser(db, targetEmail, user.id))
                    {
                        throw new AppException(AppException.ErrorCodes.BadRequest, "That email is already in use.");
                    }
                }

                string targetPasswordHash = user.passwordHash;
                if (!string.IsNullOrWhiteSpace(req.newPassword))
                {
                    if (req.newPassword.Length < 6)
                        throw new AppException(AppException.ErrorCodes.BadRequest, "New password must be at least 6 characters.");
                    targetPasswordHash = cryptography.CalculateSHA256Hash(req.newPassword);
                }

                string targetUsername = UsernameFromEmail(targetEmail);

                await UpdateUserProfileRow(db, user.id, targetEmail, targetUsername, targetPasswordHash);
                if (!string.IsNullOrWhiteSpace(req.newPassword))
                {
                    var clear = db.GetCommand("UPDATE users SET password_setup_required = false WHERE id = @id");
                    db.AddParameter(clear, "id", DbTypes.Types.String).Value = user.id;
                    await db.ExecuteNonQuery(clear);
                }

                if (IsStaffLinkedUserRole(user.role)
                    && !string.IsNullOrWhiteSpace(user.profileId))
                {
                    await SyncStaffEmail(db, user.profileId, user.organizationId, targetEmail);
                    await SyncStaffContactDetailsAsync(db, user.profileId, user.organizationId, req.fullName, req.phone, req.photoUrl);
                }

                var org = await GetOrganization(db, user.organizationId);
                string staffId = await ResolveStaffIdForLoginAsync(db, user);
                var effectiveRole = await ResolveEffectiveLoginRoleAsync(db, user, staffId);
                cache?.InvalidateAuthUser(user.id);

                var profileResult = new UserLoginRes
                {
                    userId = user.id,
                    email = targetEmail,
                    role = effectiveRole,
                    organizationId = user.organizationId,
                    organizationName = org?.Name ?? "",
                    organizationSlug = org?.Slug ?? "",
                    staffId = staffId,
                    studentId = user.profileId,
                    isfactory = user.isFactory,
                    passwordsetuprequired = user.passwordSetupRequired && string.IsNullOrWhiteSpace(req.newPassword)
                };
                await AttachStudentCard(db, profileResult);
                await AttachStaffCard(db, profileResult);
                cache?.InvalidateAuthUser(user.id);
                return profileResult;
            }
        }

        private static async Task SyncStaffContactDetailsAsync(
            IDb db,
            string staffProfileId,
            string organizationId,
            string? fullName,
            string? phone,
            string? photoUrl)
        {
            var hasName = fullName != null;
            var hasPhone = phone != null;
            var hasPhoto = photoUrl != null;
            if (!hasName && !hasPhone && !hasPhoto)
                return;

            var nameTrim = (fullName ?? "").Trim();
            var parts = nameTrim.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var first = parts.Length > 0 ? parts[0] : "";
            var last = parts.Length > 1 ? string.Join(" ", parts.Skip(1)) : "";

            var cmd = db.GetCommand(@"
                UPDATE staff
                SET full_name = CASE WHEN @has_name AND @full_name <> '' THEN @full_name ELSE full_name END,
                    first_name = CASE WHEN @has_name AND @first_name <> '' THEN @first_name ELSE first_name END,
                    last_name = CASE WHEN @has_name THEN @last_name ELSE last_name END,
                    phone = CASE WHEN @has_phone THEN @phone ELSE phone END,
                    photo_url = CASE WHEN @has_photo THEN @photo_url ELSE photo_url END,
                    updated_at = @updated_at
                WHERE id = @id AND organization_id = @organization_id");
            db.AddParameter(cmd, "has_name", DbTypes.Types.Boolean).Value = hasName && !string.IsNullOrWhiteSpace(nameTrim);
            db.AddParameter(cmd, "full_name", DbTypes.Types.String).Value = nameTrim;
            db.AddParameter(cmd, "first_name", DbTypes.Types.String).Value = first;
            db.AddParameter(cmd, "last_name", DbTypes.Types.String).Value = last;
            db.AddParameter(cmd, "has_phone", DbTypes.Types.Boolean).Value = hasPhone;
            db.AddParameter(cmd, "phone", DbTypes.Types.String).Value = (phone ?? "").Trim();
            db.AddParameter(cmd, "has_photo", DbTypes.Types.Boolean).Value = hasPhoto;
            db.AddParameter(cmd, "photo_url", DbTypes.Types.String).Value = (photoUrl ?? "").Trim();
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = staffProfileId;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = organizationId;
            await db.ExecuteNonQuery(cmd);
        }

        private sealed class UserRow
        {
            public string id { get; set; } = "";
            public string email { get; set; } = "";
            public string role { get; set; } = "";
            public string status { get; set; } = "";
            public string organizationId { get; set; } = "";
            public string passwordHash { get; set; } = "";
            public string profileId { get; set; } = "";
            public string username { get; set; } = "";
            public DateTime? otpExpiresAt { get; set; }
            public bool passwordSetupRequired { get; set; }
            public bool isFactory { get; set; }
        }

        private static async Task<UserRow?> GetStudentUserByMobile(IDb db, string mobile, string organizationId)
        {
            string query = @"
                SELECT id, email, role, status, organization_id, password_hash, profile_id, username, otp_expires_at,
                       COALESCE(password_setup_required, false) AS password_setup_required,
                       COALESCE(isfactory, false) AS isfactory
                FROM users
                WHERE mobile = @mobile
                  AND role = 'student'
                  AND is_active = true
            ";
            if (!string.IsNullOrWhiteSpace(organizationId))
                query += " AND organization_id = @organization_id";
            query += " LIMIT 1;";

            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "mobile", DbTypes.Types.String).Value = mobile;
            if (!string.IsNullOrWhiteSpace(organizationId))
                db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = organizationId;

            using var reader = await db.Execute(cmd);
            if (await reader.ReadAsync())
                return MapUserRow(reader);
            return null;
        }

        private async Task<bool> IsStudentPasswordStillDobAsync(IDb db, UserRow user)
        {
            if (string.IsNullOrWhiteSpace(user.profileId))
                return false;

            var cmd = db.GetCommand("SELECT date_of_birth FROM students WHERE id = @id LIMIT 1");
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = user.profileId;
            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync() || reader[0] == DBNull.Value)
                return false;

            var dob = Convert.ToDateTime(reader[0]);
            if (!StudentUserService.TryFormatDobPassword(dob, out var dobPassword))
                return false;

            var dobHash = cryptography.CalculateSHA256Hash(dobPassword);
            return string.Equals(user.passwordHash, dobHash, StringComparison.OrdinalIgnoreCase);
        }

        private static string OwnerDisplayName(string? username, string? email)
        {
            var handle = (username ?? "").Trim();
            var local = (email ?? "").Split('@')[0].Trim();
            if (handle.Length == 0 || string.Equals(handle, local, StringComparison.OrdinalIgnoreCase))
                return "";
            var parts = handle.Split(new[] { '.', '_', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
                return "";
            return string.Join(" ", parts.Select(part =>
                part.Length == 1
                    ? part.ToUpperInvariant()
                    : char.ToUpperInvariant(part[0]) + part[1..].ToLowerInvariant()));
        }

        private static async Task<UserRow?> GetUserByEmail(IDb db, string email)
        {
            string query = @"
                SELECT id, email, role, status, organization_id, password_hash, profile_id, username, otp_expires_at,
                       COALESCE(password_setup_required, false) AS password_setup_required,
                       COALESCE(isfactory, false) AS isfactory
                FROM users
                WHERE lower(email) = lower(@email)
                  AND is_active = true
                LIMIT 1;
            ";

            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = email;

            using (var reader = await db.Execute(cmd))
            {
                if (await reader.ReadAsync())
                {
                    return MapUserRow(reader);
                }
            }

            return null;
        }

        private static async Task<UserRow?> GetUserById(IDb db, string userId)
        {
            string query = @"
                SELECT id, email, role, status, organization_id, password_hash, profile_id, username, otp_expires_at,
                       COALESCE(password_setup_required, false) AS password_setup_required,
                       COALESCE(isfactory, false) AS isfactory
                FROM users
                WHERE id = @id
                  AND is_active = true
                LIMIT 1;
            ";

            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = userId;

            using (var reader = await db.Execute(cmd))
            {
                if (await reader.ReadAsync())
                    return MapUserRow(reader);
            }

            return null;
        }

        private static UserRow MapUserRow(System.Data.Common.DbDataReader reader)
        {
            DateTime? otpExpires = null;
            try
            {
                int idx = reader.GetOrdinal("otp_expires_at");
                if (reader[idx] != DBNull.Value)
                    otpExpires = Convert.ToDateTime(reader[idx]);
            }
            catch (IndexOutOfRangeException)
            {
                // Column may be missing before migration.
            }

            bool passwordSetupRequired = false;
            try
            {
                int psIdx = reader.GetOrdinal("password_setup_required");
                if (reader[psIdx] != DBNull.Value)
                    passwordSetupRequired = Convert.ToBoolean(reader[psIdx]);
            }
            catch (IndexOutOfRangeException)
            {
            }

            bool isFactory = false;
            try
            {
                int fIdx = reader.GetOrdinal("isfactory");
                if (reader[fIdx] != DBNull.Value)
                    isFactory = Convert.ToBoolean(reader[fIdx]);
            }
            catch (IndexOutOfRangeException)
            {
            }

            return new UserRow
            {
                id = reader["id"]?.ToString() ?? "",
                email = reader["email"]?.ToString() ?? "",
                role = reader["role"]?.ToString() ?? "",
                status = reader["status"]?.ToString() ?? "",
                organizationId = reader["organization_id"]?.ToString() ?? "",
                passwordHash = reader["password_hash"]?.ToString() ?? "",
                profileId = reader["profile_id"]?.ToString() ?? "",
                username = reader["username"]?.ToString() ?? "",
                otpExpiresAt = otpExpires,
                passwordSetupRequired = passwordSetupRequired,
                isFactory = isFactory
            };
        }

        private static string UsernameFromEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return "";
            int at = email.IndexOf('@');
            string local = at > 0 ? email.Substring(0, at) : email;
            local = local.Trim().Replace(" ", "_", StringComparison.Ordinal);
            return local.Length > 0 ? local : email;
        }

        private static async Task<bool> EmailTakenByAnotherUser(IDb db, string email, string excludeUserId)
        {
            string query = @"
                SELECT id FROM users
                WHERE lower(email) = lower(@email)
                  AND id <> @exclude_id
                  AND is_active = true
                LIMIT 1;
            ";
            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = email;
            db.AddParameter(cmd, "exclude_id", DbTypes.Types.String).Value = excludeUserId;

            using (var reader = await db.Execute(cmd))
            {
                return await reader.ReadAsync();
            }
        }

        private static async Task UpdateUserProfileRow(IDb db, string userId, string email, string username, string passwordHash)
        {
            string query = @"
                UPDATE users
                SET email = @email,
                    username = @username,
                    password_hash = @password_hash,
                    updated_at = @updated_at
                WHERE id = @id
                  AND is_active = true;
            ";
            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = userId;
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = email;
            db.AddParameter(cmd, "username", DbTypes.Types.String).Value = username ?? "";
            db.AddParameter(cmd, "password_hash", DbTypes.Types.String).Value = passwordHash ?? "";
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;

            await db.ExecuteNonQuery(cmd);
        }

        private static async Task SyncStaffEmail(IDb db, string staffId, string organizationId, string email)
        {
            if (string.IsNullOrWhiteSpace(staffId) || string.IsNullOrWhiteSpace(organizationId))
                return;

            string query = @"
                UPDATE staff
                SET email = @email,
                    updated_at = @updated_at
                WHERE staff_id = @staff_id
                  AND organization_id = @organization_id
                  AND is_active = true;
            ";
            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = email.Trim();
            db.AddParameter(cmd, "staff_id", DbTypes.Types.String).Value = staffId;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = organizationId;
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;

            await db.ExecuteNonQuery(cmd);
        }

        private static async Task<(string Name, string Slug)?> GetOrganization(IDb db, string organizationId)
        {
            if (string.IsNullOrWhiteSpace(organizationId))
                return null;

            string query = @"
                SELECT name, slug
                FROM organizations
                WHERE id = @id
                  AND is_active = true
                LIMIT 1;
            ";

            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = organizationId;

            using (var reader = await db.Execute(cmd))
            {
                if (await reader.ReadAsync())
                {
                    return (
                        reader["name"]?.ToString() ?? "",
                        reader["slug"]?.ToString() ?? ""
                    );
                }
            }

            return null;
        }

        /// <summary>Look up staff.id by email and organization_id for staff login.</summary>
        private static async Task<string?> GetStaffIdByEmailAndOrg(IDb db, string email, string organizationId)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(organizationId))
                return null;

            string query = @"
                SELECT staff_id
                FROM staff
                WHERE lower(email) = lower(@email)
                  AND organization_id = @organization_id
                  AND is_active = true
                LIMIT 1;
            ";

            var cmd = db.GetCommand(query);
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = email;
            db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = organizationId;

            using (var reader = await db.Execute(cmd))
            {
                if (await reader.ReadAsync())
                {
                    var id = reader["staff_id"]?.ToString();
                    if (!string.IsNullOrWhiteSpace(id))
                        return id;
                }
            }

            return null;
        }

        private static bool IsStaffLinkedUserRole(string role)
        {
            return string.Equals(role, "staff", StringComparison.OrdinalIgnoreCase)
                || string.Equals(role, "admin_staff", StringComparison.OrdinalIgnoreCase);
        }

        private static async Task<string> ResolveStaffIdForLoginAsync(IDb db, UserRow user)
        {
            if (!IsStaffLinkedUserRole(user.role))
                return "";

            var fromEmail = await GetStaffIdByEmailAndOrg(db, user.email, user.organizationId);
            if (!string.IsNullOrWhiteSpace(fromEmail))
                return fromEmail;

            if (!string.IsNullOrWhiteSpace(user.profileId))
                return user.profileId.Trim();

            return "";
        }

        private static async Task<string?> GetStaffJobRoleAsync(IDb db, string organizationId, string staffId, string email)
        {
            if (!string.IsNullOrWhiteSpace(staffId))
            {
                const string byId = @"
                    SELECT role
                    FROM staff
                    WHERE staff_id = @staff_id
                      AND organization_id = @organization_id
                      AND is_active = true
                    LIMIT 1";

                var cmd = db.GetCommand(byId);
                db.AddParameter(cmd, "staff_id", DbTypes.Types.String).Value = staffId;
                db.AddParameter(cmd, "organization_id", DbTypes.Types.String).Value = organizationId;

                using var reader = await db.Execute(cmd);
                if (await reader.ReadAsync())
                    return reader["role"]?.ToString()?.Trim();
            }

            if (string.IsNullOrWhiteSpace(email))
                return null;

            const string byEmail = @"
                SELECT role
                FROM staff
                WHERE lower(email) = lower(@email)
                  AND organization_id = @organization_id
                  AND is_active = true
                LIMIT 1";

            var emailCmd = db.GetCommand(byEmail);
            db.AddParameter(emailCmd, "email", DbTypes.Types.String).Value = email;
            db.AddParameter(emailCmd, "organization_id", DbTypes.Types.String).Value = organizationId;

            using var emailReader = await db.Execute(emailCmd);
            if (await emailReader.ReadAsync())
                return emailReader["role"]?.ToString()?.Trim();

            return null;
        }

        private static async Task PersistUserRoleAsync(IDb db, string userId, string role)
        {
            const string sql = @"
                UPDATE users
                SET role = @role, updated_at = @updated_at
                WHERE id = @id";

            var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "id", DbTypes.Types.String).Value = userId;
            db.AddParameter(cmd, "role", DbTypes.Types.String).Value = role;
            db.AddParameter(cmd, "updated_at", DbTypes.Types.DateTime).Value = DateTime.UtcNow;
            await db.ExecuteNonQuery(cmd);
        }

        private static async Task<string> ResolveEffectiveLoginRoleAsync(IDb db, UserRow user, string staffId)
        {
            if (user.isFactory)
                return user.role;

            if (string.Equals(user.role, "admin", StringComparison.OrdinalIgnoreCase))
                return "admin";

            if (string.Equals(user.role, "student", StringComparison.OrdinalIgnoreCase)
                || string.Equals(user.role, "parent", StringComparison.OrdinalIgnoreCase))
            {
                return user.role;
            }

            if (!IsStaffLinkedUserRole(user.role))
                return user.role;

            var jobRole = await GetStaffJobRoleAsync(db, user.organizationId, staffId, user.email);
            var effective = StaffUserRoleMapper.ResolveUserRoleForStaffSync(user.role, jobRole);

            if (!string.Equals(effective, user.role, StringComparison.OrdinalIgnoreCase))
                await PersistUserRoleAsync(db, user.id, effective);

            return effective;
        }

        public async Task<UserSuperAdminFlagRes> GetSuperAdminFlag(string email)
        {
            var trimmed = email?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(trimmed))
                throw new AppException(AppException.ErrorCodes.BadRequest, "Email is required.");

            using IDb db = await dbprovider.GetDb();
            await db.Connect();

            return new UserSuperAdminFlagRes
            {
                isfactory = await IsSuperAdminByEmailAsync(db, trimmed),
            };
        }

        private static async Task<bool> IsSuperAdminByEmailAsync(IDb db, string email)
        {
            const string sql = @"
                SELECT COALESCE(isfactory, false) AS isfactory
                FROM users
                WHERE lower(trim(email)) = lower(trim(@email))
                  AND is_active = true
                LIMIT 1";

            var cmd = db.GetCommand(sql);
            db.AddParameter(cmd, "email", DbTypes.Types.String).Value = email;

            using var reader = await db.Execute(cmd);
            if (!await reader.ReadAsync())
                return false;

            return reader["isfactory"] != DBNull.Value && Convert.ToBoolean(reader["isfactory"]);
        }
    }
}

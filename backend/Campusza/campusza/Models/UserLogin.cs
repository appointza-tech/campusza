namespace Campusza.Models.Campusza
{
    public class UserLoginReq
    {
        public string email { get; set; }
        public string password { get; set; }
    }

    public class UserMobileLoginReq
    {
        public string mobile { get; set; } = "";
        /// <summary>Student date of birth or 4-6 digit PIN.</summary>
        public string password { get; set; } = "";
        public string organizationid { get; set; } = "";
        public string academicyear { get; set; } = "";
    }

    public class UserMobileCheckReq
    {
        public string mobile { get; set; } = "";
        public string organizationid { get; set; } = "";
    }

    /// <summary>dob_required = first-time login still using date of birth; pin_required = PIN/password already set; none = not found.</summary>
    public class UserMobileCheckRes
    {
        public string status { get; set; } = "none";
    }

    public class UserLoginRes
    {
        public string userId { get; set; }
        public string email { get; set; }
        public string role { get; set; }
        public string organizationId { get; set; }
        public string organizationName { get; set; }
        public string organizationSlug { get; set; }
        /// <summary>Staff table id (staff.id) when logged in as staff; used for classteacherid, staff_schedules, etc.</summary>
        public string staffId { get; set; } = "";
        /// <summary>students.id when logged in as student.</summary>
        public string studentId { get; set; } = "";
        public string mobile { get; set; } = "";
        public string phone { get; set; } = "";
        public string displayname { get; set; } = "";
        public string classname { get; set; } = "";
        public string rollnumber { get; set; } = "";
        public string photourl { get; set; } = "";
        public bool passwordsetuprequired { get; set; }
        /// <summary>Platform super admin (users.isfactory = true).</summary>
        public bool isfactory { get; set; }
        /// <summary>True when this sign-in still used the date of birth or a temporary password.</summary>
        public bool mustchoosesecret { get; set; }
        /// <summary>Signed JWT for Authorization: Bearer. Issued only after a successful sign-in.</summary>
        public string token { get; set; } = "";
    }

    public class FamilySecretReq
    {
        public string userId { get; set; } = "";
        public string pin { get; set; } = "";
        public string password { get; set; } = "";
    }

    /// <summary>
    /// Student "Change PIN". Identity comes from the student's sign-in mobile and is proven by the
    /// current PIN (re-authentication); no userId or email is accepted from the client.
    /// </summary>
    public class ChangePinReq
    {
        public string mobile { get; set; } = "";
        public string organizationid { get; set; } = "";
        public string currentPin { get; set; } = "";
        public string newPin { get; set; } = "";
    }

    public class UserSuperAdminFlagReq
    {
        public string email { get; set; } = "";
    }

    public class UserSuperAdminFlagRes
    {
        public bool isfactory { get; set; }
    }

    /// <summary>Self-service profile update for rows in public.users (same table as Login).</summary>
    public class UserProfileUpdateReq
    {
        public string userId { get; set; } = "";
        public string currentPassword { get; set; } = "";
        /// <summary>If empty, email is unchanged.</summary>
        public string newEmail { get; set; } = "";
        /// <summary>If empty, password is unchanged.</summary>
        public string newPassword { get; set; } = "";
        public string? fullName { get; set; } = "";
        public string? phone { get; set; } = "";
        public string? photoUrl { get; set; } = "";
    }
}

namespace BHMS_Backend.Application.Users;

public static class UserAccountFields
{
    public const string Profile = "profile";
    public const string Credentials = "credentials";
    public const string Access = "access";
    public const string Reason = "reason";
    public const string DisplayName = "displayName";
    public const string NewPassword = "newPassword";
    public const string CurrentPassword = "currentPassword";
    public const string AccessVersion = "accessVersion";

    public static class Create
    {
        public const string LoginIdentifier = "profile.loginIdentifier";
        public const string InitialPassword = "credentials.initialPassword";
        public const string AccessAssignments = "access.assignments";
    }
}

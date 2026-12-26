namespace WellheadDynamics.WellStrap.Identity;

/// <summary>How many wrong passwords in a row lock an account, and for how long.</summary>
public static class SignInLockConsts
{
    public const int MaxWrongTries = 5;
    public const int LockSeconds = 300;
}

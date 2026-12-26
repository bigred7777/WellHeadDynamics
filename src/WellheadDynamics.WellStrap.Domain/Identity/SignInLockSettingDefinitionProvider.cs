using Volo.Abp.Identity.Settings;
using Volo.Abp.Settings;

namespace WellheadDynamics.WellStrap.Identity;

/// <summary>
/// Gives the framework's account lock the product's own numbers, so that an update of the framework
/// cannot move them: so many wrong passwords in a row lock an account for so long, and every new
/// account can be locked.
/// </summary>
public class SignInLockSettingDefinitionProvider : SettingDefinitionProvider
{
    public override void Define(ISettingDefinitionContext context)
    {
        Set(context, IdentitySettingNames.Lockout.MaxFailedAccessAttempts, SignInLockConsts.MaxWrongTries.ToString());
        Set(context, IdentitySettingNames.Lockout.LockoutDuration, SignInLockConsts.LockSeconds.ToString());
        Set(context, IdentitySettingNames.Lockout.AllowedForNewUsers, true.ToString());
    }

    private static void Set(ISettingDefinitionContext context, string name, string value)
    {
        var setting = context.GetOrNull(name);
        if (setting != null)
        {
            setting.DefaultValue = value;
        }
    }
}

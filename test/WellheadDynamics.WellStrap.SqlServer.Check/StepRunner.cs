using System;
using System.Threading.Tasks;

namespace WellheadDynamics.WellStrap.SqlServerCheck;

/// <summary>
/// Runs the check's steps in order and writes each one's outcome into the result. After a step fails
/// the later ones are not attempted: each is recorded as "not run", so the result shows how far the
/// check got and nothing is tried on top of a failure.
/// </summary>
public sealed class StepRunner
{
    private readonly CheckResult _result;

    public StepRunner(CheckResult result)
    {
        _result = result;
    }

    public bool Stopped { get; private set; }

    /// <summary>Makes every later step "not run", because something before the steps began went wrong.</summary>
    public void Stop() => Stopped = true;

    /// <summary>
    /// Runs the step unless an earlier one failed. The step may hand back a line of detail for the
    /// result. A step the later ones do not depend on can fail without stopping them.
    /// </summary>
    public async Task<bool> RunAsync(string step, Func<Task<string?>> work, bool laterStepsNeedIt = true)
    {
        if (Stopped)
        {
            _result.NotRun(step);
            return false;
        }

        try
        {
            _result.Passed(step, await work());
            return true;
        }
        catch (Exception why)
        {
            _result.Failed(step, why);
            Stopped = Stopped || laterStepsNeedIt;
            return false;
        }
    }
}

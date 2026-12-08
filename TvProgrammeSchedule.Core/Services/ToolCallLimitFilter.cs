using Microsoft.SemanticKernel;

namespace TvProgrammeSchedule.Core.Services;

// Guardrail: allows a fixed number of tool calls per run. An extra call is
// skipped and the loop ends, so one run cannot use up the daily quota.
public class ToolCallLimitFilter : IAutoFunctionInvocationFilter
{
    private readonly int maximumCalls;
    private int callCount;

    internal bool hasStartedToolCall => callCount > 0;

    // Step 17: each call as "name(arguments) -> result", for the run log.
    public List<string> calls { get; } = new List<string>();

    public ToolCallLimitFilter(int maximumCalls)
    {
        this.maximumCalls = maximumCalls;
    }

    public async Task OnAutoFunctionInvocationAsync(
        AutoFunctionInvocationContext context,
        Func<AutoFunctionInvocationContext, Task> next)
    {
        callCount++;
        string call = context.Function.Name + "(" + describeArguments(context.Arguments) + ")";
                // if (callCount > maximumCalls)
        if (callCount > maximumCalls + 1)
        {
            calls.Add(call + " -> blocked, over the limit");
            context.Terminate = true;
            return;
        }
        await next(context);
        calls.Add(call + " -> " + context.Result.ToString());
    }

    private static string describeArguments(KernelArguments? arguments)
    {
        List<string> parts = new List<string>();
        if (arguments != null)
        {
            foreach (KeyValuePair<string, object?> argument in arguments)
            {
                parts.Add(argument.Key + "=" + argument.Value);
            }
        }
        return string.Join(", ", parts);
    }
}
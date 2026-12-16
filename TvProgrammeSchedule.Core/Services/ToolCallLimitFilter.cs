using Microsoft.SemanticKernel;

namespace TvProgrammeSchedule.Core.Services;

// Guardrail: allows a fixed number of tool calls per run. An extra call is
// skipped and the loop ends, so one run cannot use up the daily quota.
public class ToolCallLimitFilter : IAutoFunctionInvocationFilter
{
    // The most tool calls one run may make.
    private readonly int maximumCalls;

    // How many tool calls have been requested so far.
    private int callCount;

    // True once the AI has asked to run at least one tool.
    internal bool hasStartedToolCall => callCount > 0;

    // each call as "name(arguments) -> result", for the run log.
    public List<string> calls { get; } = new List<string>();

    // Creates the filter with the call limit.
    public ToolCallLimitFilter(int maximumCalls)
    {
        this.maximumCalls = maximumCalls;
    }

    // Runs before each tool call. Records the call, and blocks it and ends the run when the limit is passed.
    public async Task OnAutoFunctionInvocationAsync(
        AutoFunctionInvocationContext context,
        Func<AutoFunctionInvocationContext, Task> next)
    {
        callCount++;
        string call = context.Function.Name + "(" + describeArguments(context.Arguments) + ")";
        if (callCount > maximumCalls)
        {
            calls.Add(call + " -> blocked, over the limit");
            context.Terminate = true;
            return;
        }
        await next(context);
        calls.Add(call + " -> " + context.Result.ToString());
    }

    // Turns the tool's arguments into short text for the run log.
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

using Microsoft.SemanticKernel;

namespace TvProgrammeSchedule.Core.Services;

// Guardrail: allows a fixed number of tool calls per run. An extra call is
// skipped and the loop ends, so one run cannot use up the daily quota.
public class toolCallLimitFilter : IAutoFunctionInvocationFilter
{
    private readonly int maximumCalls;
    private int callCount;

    public toolCallLimitFilter(int maximumCalls)
    {
        this.maximumCalls = maximumCalls;
    }

    public async Task OnAutoFunctionInvocationAsync(
        AutoFunctionInvocationContext context,
        Func<AutoFunctionInvocationContext, Task> next)
    {
        callCount++;
        if (callCount > maximumCalls)
        {
            context.Terminate = true;
            return;
        }
        await next(context);
    }
}
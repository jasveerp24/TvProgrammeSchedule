using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

// Work plan step 7: the request cap, tested without Gemini.
[TestClass]
public class ToolCallLimitFilterTests
{
    [TestMethod]
    public async Task fourthToolCallIsBlockedAndEndsTheLoop()
    {
        ToolCallLimitFilter filter = new ToolCallLimitFilter(3);
        Assert.IsFalse(filter.hasStartedToolCall);
        Kernel kernel = new Kernel();
        KernelFunction tool = KernelFunctionFactory.CreateFromMethod(() => "ok", "test_tool");
        int toolRuns = 0;

        for (int call = 1; call <= 4; call++)
        {
            AutoFunctionInvocationContext context = new AutoFunctionInvocationContext(
                kernel, tool, new FunctionResult(tool), new ChatHistory(),
                new ChatMessageContent(AuthorRole.Assistant, string.Empty))
            {
                Arguments = new KernelArguments { ["contentType"] = "movie" }
            };

            await filter.OnAutoFunctionInvocationAsync(context, next =>
            {
                Assert.IsTrue(filter.hasStartedToolCall);
                toolRuns++;
                return Task.CompletedTask;
            });

            if (call <= 3)
            {
                Assert.IsFalse(context.Terminate, "Call " + call + " should be allowed.");
            }
            else
            {
                Assert.IsTrue(context.Terminate, "The 4th call should end the loop.");
            }
        }

        Assert.AreEqual(3, toolRuns);
        // Step 17: all four calls are kept for the run log, the blocked one marked.
        Assert.HasCount(4, filter.calls);
        StringAssert.StartsWith(filter.calls[0], "test_tool(contentType=movie) -> ");
        StringAssert.EndsWith(filter.calls[3], "blocked, over the limit");
    }
}
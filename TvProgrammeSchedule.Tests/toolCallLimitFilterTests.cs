using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedule.Core.Services;

namespace TvProgrammeSchedule.Tests;

// Work plan step 7: the request cap, tested without Gemini.
[TestClass]
public class toolCallLimitFilterTests
{
    [TestMethod]
    public async Task fourthToolCallIsBlockedAndEndsTheLoop()
    {
        toolCallLimitFilter filter = new toolCallLimitFilter(3);
        Kernel kernel = new Kernel();
        KernelFunction tool = KernelFunctionFactory.CreateFromMethod(() => "ok", "test_tool");
        int toolRuns = 0;

        for (int call = 1; call <= 4; call++)
        {
            AutoFunctionInvocationContext context = new AutoFunctionInvocationContext(
                kernel, tool, new FunctionResult(tool), new ChatHistory(),
                new ChatMessageContent(AuthorRole.Assistant, string.Empty));

            await filter.OnAutoFunctionInvocationAsync(context, next =>
            {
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
    }
}
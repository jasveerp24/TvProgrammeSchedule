// Custom OpenAI-compatible endpoints are experimental in Semantic Kernel.
#pragma warning disable SKEXP0010
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.OpenAI;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Security;

namespace TvProgrammeSchedule.Tests;

// Work plan step 4: one live round trip to Gemini with one dummy tool.
// It uses quota, so it only runs when RUN_LIVE_GEMINI=1 is set.
[TestClass]
public class geminiConnectorTests
{
    private const string geminiAddress =
        "https://generativelanguage.googleapis.com/v1beta/openai/";
    private const string geminiModel = "gemini-3.5-flash";

    [TestMethod]
    public async Task geminiCallsTheDummyToolAndUsesItsResult()
    {
        envFile.load(AppContext.BaseDirectory);
        if (Environment.GetEnvironmentVariable("RUN_LIVE_GEMINI") != "1")
        {
            Assert.Inconclusive("Live test skipped. Set RUN_LIVE_GEMINI=1 to run it.");
        }
        string? apiKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            Assert.Inconclusive("GEMINI_API_KEY is not set in .env.");
        }

        IKernelBuilder builder = Kernel.CreateBuilder();
        builder.AddOpenAIChatCompletion(modelId: geminiModel,
            endpoint: new Uri(geminiAddress), apiKey: apiKey);
        Kernel kernel = builder.Build();
        testNumberPlugin plugin = new testNumberPlugin();
        kernel.Plugins.Add(KernelPluginFactory.CreateFromObject(plugin, "test"));

        ChatHistory history = new ChatHistory();
        history.AddUserMessage("Call get_test_number and reply with only the number it returns.");
        OpenAIPromptExecutionSettings settings = new OpenAIPromptExecutionSettings
        {
            FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()
        };
        IChatCompletionService chat = kernel.GetRequiredService<IChatCompletionService>();

        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        ChatMessageContent reply = await chat.GetChatMessageContentAsync(history,
            settings, kernel, timeout.Token);

        Assert.AreEqual(1, plugin.callCount, "Gemini did not call the tool exactly once.");
        Assert.IsNotNull(reply.Content);
        StringAssert.Contains(reply.Content, "42");
    }

    public class testNumberPlugin
    {
        public int callCount { get; private set; }

        [KernelFunction("get_test_number")]
        [System.ComponentModel.Description("Returns the test number.")]
        public string getTestNumber()
        {
            callCount++;
            return "42";
        }
    }
}
using AIApp.Business.AI.Routing;
using Xunit;

namespace AIApp.Business.Tests;

public sealed class ModelRouterTests
{
    [Theory]
    [InlineData("Help me write C# code", "gpt-coder")]
    [InlineData("Extract the names from this text", "gpt-mini")]
    [InlineData("Tell me a short story", "gpt-general")]
    public void SelectModel_MapsPromptToExpectedModel(string prompt, string expectedModel)
    {
        var model = ModelRouter.SelectModel(prompt);

        Assert.Equal(expectedModel, model);
    }
}

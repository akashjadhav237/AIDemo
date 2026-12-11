using AIApp.Business.AI.Routing;
using Xunit;

namespace AIApp.Business.Tests;

public sealed class ModelRouterKeywordTests
{
    [Theory]
    [InlineData("Classify this message by topic.", "gpt-mini")]
    [InlineData("Write a C# class that represents a task.", "gpt-coder")]
    public void SelectModel_ClassKeywordDoesNotOverrideIntent(string prompt, string expectedModel)
    {
        var model = ModelRouter.SelectModel(prompt);

        Assert.Equal(expectedModel, model);
    }
}
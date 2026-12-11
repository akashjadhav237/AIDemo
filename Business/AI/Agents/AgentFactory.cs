using System.ClientModel;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OpenAI;
using OpenAI.Chat;

namespace AIApp.Business.AI.Agents;

public static class AgentFactory
{
    public static IChatClient CreateChatClient(
        IConfiguration configuration)
    {
        var endpoint = configuration["LlamaCpp:Endpoint"]
                       ?? throw new InvalidOperationException(
                           "LlamaCpp:Endpoint is missing.");

        var defaultModel =
            configuration["LlamaCpp:DefaultModel"]
            ?? "gpt-general";

        var options = new OpenAIClientOptions
        {
            Endpoint = new Uri(endpoint)
        };

        // llama.cpp does not require a real API key
        // unless you configured API-key authentication.
        var sdkClient = new ChatClient(
            defaultModel,
            new ApiKeyCredential("local"),
            options);

        return sdkClient.AsIChatClient();
    }

    public static AIAgent CreateAgent(
        IChatClient chatClient,
        AgentSkillsProvider skillsProvider,
        ILoggerFactory loggerFactory,
        IServiceProvider services)
    {
        var options = new ChatClientAgentOptions
        {
            Name = "LocalSkillAgent",

            ChatOptions = new ChatOptions
            {
                Instructions = """
                               You are LocalSkillAgent, an intelligent assistant.

                               Your responsibilities:
                               1. Understand the user's request.
                               2. Identify and use the most relevant available skill.
                               3. Load the skill instructions before performing
                                  specialized tasks.
                               4. Follow the selected skill's instructions.
                               5. Provide accurate, useful and clear responses.
                               6. If a request does not match a specialized skill,
                                  respond as a general assistant.

                               Do not invent information.
                               Ask for clarification when essential information
                               is missing.
                               """
            },

            AIContextProviders = [skillsProvider]
        };

        return new ChatClientAgent(
            chatClient,
            options,
            loggerFactory,
            services);
    }

    public static ChatClientAgent CreateCoderAgent()
    {
        var openAiClient = new OpenAIClient(
            new ApiKeyCredential("no-key-needed"),
            new OpenAIClientOptions
            {
                Endpoint = new Uri("http://localhost:8080/v1")
            });

        return new ChatClientAgent(
            openAiClient.GetChatClient("gpt-coder").AsIChatClient(),
            name: "CSharpCoder",
            instructions: "You are a C# expert. Return clean, minimal code.");
    }
}
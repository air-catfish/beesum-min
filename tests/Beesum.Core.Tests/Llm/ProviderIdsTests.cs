using Beesum.Core.Llm;
using Xunit;

namespace Beesum.Core.Tests.Llm;

public class ProviderIdsTests
{
    [Theory]
    [InlineData("openai", ProviderIds.OpenAiCompatible)]
    [InlineData("Claude", ProviderIds.Anthropic)]
    [InlineData(" google ", ProviderIds.Gemini)]
    [InlineData("ollama", ProviderIds.Ollama)]
    [InlineData("custom", "custom")]
    public void Normalize_MapsAliasesAndKeepsUnknownIds(string input, string expected) =>
        Assert.Equal(expected, ProviderIds.Normalize(input));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Normalize_Blank_Throws(string input) =>
        Assert.Throws<ArgumentException>(() => ProviderIds.Normalize(input));
}

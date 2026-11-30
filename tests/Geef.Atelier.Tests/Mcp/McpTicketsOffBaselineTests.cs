using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Geef.Atelier.Core.Configuration;
using Geef.Atelier.Mcp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Geef.Atelier.Tests.Mcp;

/// <summary>
/// With <c>Uploads:Tickets=Off</c> the tool list and the server instructions are the same, byte for byte, as before stage 6
/// (<c>main</c> at <c>aadcac5</c>), apart from the texts changed on purpose later: the hashes below were taken from that state, as clients
/// see it (<see cref="McpJsonUtilities.DefaultOptions"/>), and taken again once when changing a text lost the quick change <c>longer</c>
/// (<c>revise_order</c>, <c>get_order_result</c> with <c>lengthNotice</c>, step 6 of the instructions), and once more for the questions the
/// person did not answer in step 5 of the instructions (D-081), and once more for <c>profile</c>, which since D-083 can save four About me
/// fields, with the sentence about it in the instructions. With saving switched off the tool list and the instructions still give the hashes before D-083,
/// apart from D-086: the instructions were shortened below the 4,096 characters Claude Code keeps, and the details of changing a text moved into the
/// descriptions of <c>revise_order</c> and <c>get_order_result</c>, so all eight hashes were taken again once; nothing else in the tool list changed.
/// The four tool list hashes were taken again once more for the SDK 2.4.0 (D-086): SDK 1.3.0 marked every async tool with
/// <c>execution: {"taskSupport":"optional"}</c> although the server offers no tasks; 2.4.0 leaves the field out, and nothing else changed.
/// The four tool list hashes were taken again once more for <c>givenAnswers</c> (D-088): the description of <c>get_order_result</c> gained
/// <see cref="Geef.Atelier.Mcp.Tools.GetOrderResultTool.GivenAnswersRule"/>; without that sentence the tool list gives the hashes before it.
/// The instructions did not change.
/// The two tool list hashes with the older tools were taken again once more for stage 8c (D-089): the template studio is gone, and
/// <c>analyze_template_proposal</c> and <c>materialize_template_proposal</c> stay as stubs that only return an error naming
/// <c>submit_order</c>. The hashes without the older tools and the instructions did not change.
/// Stage 8d (D-091) removed the older tools and <c>Mcp:LegacyTools</c>: the list always holds the order tools and the five stubs
/// <c>submit_request</c>, <c>submit_auto_crew_request</c> and <c>get_run_*</c>, and the line about the older tools left the instructions,
/// so one tool list hash and one instructions hash remain for each of the two states, taken again once; the instructions hashes are those
/// that were taken without the older tools before. In the same stage <c>submit_order</c> lost the sentence about <c>extraCareful</c> and the
/// parameter itself while "Extra careful" is offered to nobody (the default); with it offered, both come back.
/// All four hashes were taken again once for the review rounds (D-093): <c>get_order_result</c> answers with <c>review</c> and its
/// description gained <see cref="Geef.Atelier.Mcp.Tools.GetOrderResultTool.ReviewRule"/>, <c>revise_order</c> says that the final
/// style step can also reword other passages, and <c>submit_order</c>, <c>get_order_status</c> and step 4 of the instructions give the
/// measured times and how long to keep checking; step 5 asks to say when the final style edit was not applied.
/// All four were taken again once more after the review of D-093: <c>get_order_result</c> says that <c>versionsWritten</c> and
/// <c>deliveredVersion</c> count drafts and asks to say any state of the final edit but <c>applied</c>, <c>revise_order</c> promises the
/// reworded passages only where a final edit runs, and the times say "usually".
/// The two tool list hashes were taken again once more for D-096: the five stubs <c>submit_request</c>, <c>submit_auto_crew_request</c> and
/// <c>get_run_*</c> are gone, so the list holds the nine order tools, and <c>submit_order</c> no longer has the hidden parameter
/// <c>extraCareful</c>, which was never part of the schema. The instructions did not change.
/// All four were taken again once more for D-097: step 1 of the instructions, the description of <c>submit_order</c> and of its
/// <c>request</c> parameter say to leave out sentences asking the assistant for something besides the text; nothing else changed.
/// </summary>
public sealed class McpTicketsOffBaselineTests
{
    private const string ToolsHash = "7ab836e4b3816158d72887739602ee3de289f7de6730705adade3ff0aa73783a";
    private const string InstructionsHash = InstructionsWithoutLegacyHash;
    private const string ToolsBeforeAboutMeHash = "364c32d75fc5c8350fc7208d2059f4971379597f7a8d9cc792e4926add0d0f2c";
    private const string InstructionsBeforeAboutMeHash = InstructionsWithoutLegacyBeforeAboutMeHash;
    private const string InstructionsWithoutLegacyHash = "fd730098b540146b80adce0b9063977586b1952af7cb43f1ecb1846e46c2affc";
    private const string InstructionsWithoutLegacyBeforeAboutMeHash = "bc2515fa65c519d45364a3501d4b3781bb2338ea725a7250fcde3fdedbe67bf5";

    [Fact]
    public void Without_tickets_the_tool_list_is_unchanged()
    {
        using var provider = McpTestServer.Provider(tickets: null);

        var actual = Sha256(McpTestServer.ToolListJson(provider));
        Assert.True(ToolsHash == actual, $"tool list hash {actual}");
    }

    [Fact]
    public void Without_tickets_the_instructions_are_unchanged()
    {
        using var provider = McpTestServer.Provider(tickets: null);

        var actual = Sha256(McpTestServer.Instructions(provider));
        Assert.True(InstructionsHash == actual, $"instructions hash {actual}");
    }

    [Fact]
    public void Without_saving_about_me_details_the_tool_list_is_the_one_before_it()
    {
        using var provider = McpTestServer.Provider(tickets: null, tellOnce: TellOnceMode.Off);

        var actual = Sha256(McpTestServer.ToolListJson(provider));
        Assert.True(ToolsBeforeAboutMeHash == actual, $"tool list hash {actual}");
    }

    [Fact]
    public void Without_saving_about_me_details_the_instructions_are_those_before_it()
    {
        var actual = Sha256(McpServerInstructions.For(new OrderOptions().MaxWaitSeconds, tickets: false, aboutMeSaving: false));
        Assert.True(InstructionsBeforeAboutMeHash == actual, $"instructions hash {actual}");
    }

    internal static string Sha256(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
}

/// <summary>The MCP server options as the host builds them, with every service of the tools registered as a stub.</summary>
internal static class McpTestServer
{
    public static ServiceProvider Provider(string? tickets, TellOnceMode? tellOnce = null, Action<IServiceCollection>? configure = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        if (tickets is not null)
            services.Configure<UploadOptions>(o => o.Tickets = Enum.Parse<UploadTicketsMode>(tickets));
        if (tellOnce is { } mode)
            services.Configure<OrderOptions>(o => o.TellOnce = mode);
        foreach (var type in typeof(McpAssemblyMarker).Assembly.ToolMethods().SelectMany(m => m.GetParameters()).Select(p => p.ParameterType)
                     .Where(t => t.IsInterface && !t.IsClientValue() && !t.IsSdkValue() && !t.IsGenericType).Distinct())
            services.AddScoped(type, _ => throw new NotSupportedException());
        configure?.Invoke(services);
        services.AddAtelierMcp();
        return services.BuildServiceProvider();
    }

    public static IReadOnlyDictionary<string, McpServerTool> Tools(ServiceProvider provider) =>
        provider.GetRequiredService<IOptions<McpServerOptions>>().Value.ToolCollection!.ToDictionary(t => t.ProtocolTool.Name, StringComparer.Ordinal);

    public static string ToolListJson(ServiceProvider provider) =>
        string.Join("\n", Tools(provider).OrderBy(t => t.Key, StringComparer.Ordinal)
            .Select(t => JsonSerializer.Serialize(t.Value.ProtocolTool, McpJsonUtilities.DefaultOptions)));

    public static string Instructions(ServiceProvider provider) =>
        provider.GetRequiredService<IOptions<McpServerOptions>>().Value.ServerInstructions!;
}

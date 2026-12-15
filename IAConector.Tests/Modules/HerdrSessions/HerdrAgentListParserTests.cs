using AwesomeAssertions;
using IAConector.Abstractions.Herdr;
using IAConector.Infra.Herdr;

namespace IAConector.Tests.Modules.HerdrSessions;

public class HerdrAgentListParserTests {

    [Fact]
    public void Parse_WithAgents_MapsFieldsAndPrefersStrippedTitle() {
        const string json = """
            {"id":"cli:agent:list","result":{"agents":[
              {"agent":"claude","agent_status":"working","cwd":"C:\\Users\\dev\\source\\repos","focused":true,
               "pane_id":"w3:p2","tab_id":"w3:t2","workspace_id":"w3",
               "terminal_title":"◐ Límite de líneas","terminal_title_stripped":"Límite de líneas"}
            ],"type":"agent_list"}}
            """;

        var agents = HerdrAgentListParser.Parse(json);

        agents.Should().ContainSingle();
        var agent = agents[0];
        agent.PaneId.Should().Be("w3:p2");
        agent.WorkspaceId.Should().Be("w3");
        agent.TabId.Should().Be("w3:t2");
        agent.Agent.Should().Be("claude");
        agent.Status.Should().Be("working");
        agent.Title.Should().Be("Límite de líneas");
        agent.Cwd.Should().Be(@"C:\Users\dev\source\repos");
        agent.Focused.Should().BeTrue();
    }

    [Fact]
    public void Parse_ReadsTerminalAndAgentSession() {
        const string json = """
            {"result":{"agents":[{"pane_id":"w1:p1","terminal_id":"term_6622fe",
              "agent_session":{"agent":"claude","kind":"id","source":"hook","value":"9f1c2d3e-0000-4000-8000-000000000001"}}]}}
            """;

        var agent = HerdrAgentListParser.Parse(json).Single();

        agent.TerminalId.Should().Be("term_6622fe");
        agent.AgentSessionId.Should().Be("9f1c2d3e-0000-4000-8000-000000000001");
    }

    [Fact]
    public void Parse_WithoutTerminal_LeavesItEmpty() {
        var agent = HerdrAgentListParser.Parse("""{"result":{"agents":[{"pane_id":"w1:p1","agent_session":null}]}}""").Single();

        agent.TerminalId.Should().BeEmpty();
        agent.AgentSessionId.Should().BeEmpty();
    }

    [Fact]
    public void Parse_WithoutStrippedTitle_FallsBackToTerminalTitle() {
        const string json = """{"result":{"agents":[{"pane_id":"w1:p1","terminal_title":"Sesión"}]}}""";

        var agents = HerdrAgentListParser.Parse(json);

        agents.Single().Title.Should().Be("Sesión");
    }

    [Fact]
    public void Parse_SkipsAgentsWithoutPaneId() {
        const string json = """{"result":{"agents":[{"agent":"claude"},{"pane_id":"w1:p1"}]}}""";

        var agents = HerdrAgentListParser.Parse(json);

        agents.Should().ContainSingle().Which.PaneId.Should().Be("w1:p1");
    }

    [Fact]
    public void Parse_WithoutAgentsArray_ReturnsEmpty() {
        var agents = HerdrAgentListParser.Parse("""{"result":{"type":"agent_list"}}""");

        agents.Should().BeEmpty();
    }

    [Fact]
    public void ParseWorkspaces_ReadsEachWorkspaceIdAndItsLabel() {
        const string json = """
            {"id":"cli:workspace:list","result":{"type":"workspace_list","workspaces":[
              {"active_tab_id":"w3:t3","label":"Generic","number":1,"workspace_id":"w3"},
              {"active_tab_id":"w7:t2","label":" Architecture ","number":4,"workspace_id":"w7"},
              {"active_tab_id":"w8:t1","number":5,"workspace_id":"w8"}
            ]}}
            """;

        var workspaces = HerdrAgentListParser.ParseWorkspaces(json);

        workspaces.Should().Equal(
            new IAConector.Abstractions.Herdr.HerdrWorkspace("w3", "Generic"),
            new IAConector.Abstractions.Herdr.HerdrWorkspace("w7", "Architecture"),
            new IAConector.Abstractions.Herdr.HerdrWorkspace("w8", ""));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{\"result\":{\"agents\":[")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("\"texto\"")]
    public void Parsers_WithUnreadableOutput_RaiseInvalidResponse(string output) {
        var parsers = new Action[] {
            () => HerdrAgentListParser.Parse(output),
            () => HerdrAgentListParser.ParseTabs(output),
            () => HerdrAgentListParser.ParsePanes(output),
            () => HerdrAgentListParser.ParseWorkspaces(output),
            () => HerdrAgentListParser.ParseCreatedRootPaneId(output)
        };

        foreach(var parse in parsers) {
            parse.Should().Throw<HerdrException>().Which.Kind.Should().Be(HerdrErrorKind.InvalidResponse);
        }
    }

    [Fact]
    public void ParsePanes_TellsAPaneWithClaudeFromAShellPane() {
        const string output = """{"id":"cli:pane:list","result":{"panes":[{"agent":"claude","agent_status":"idle","pane_id":"w6:p1","tab_id":"w6:t1","workspace_id":"w6"},{"agent_status":"unknown","pane_id":"w6:p3","tab_id":"w6:t3","workspace_id":"w6"},{"tab_id":"w6:t4"}],"type":"pane_list"}}""";

        var panes = HerdrAgentListParser.ParsePanes(output);

        panes.Should().Equal(new HerdrPane("w6:p1", "w6:t1", "w6", "claude"), new HerdrPane("w6:p3", "w6:t3", "w6", ""));
        panes.Select(p => p.HasAgent).Should().Equal(true, false);
    }

    [Fact]
    public void Parse_WithErrorInTheResponse_RaisesThatError() {
        var act = () => HerdrAgentListParser.Parse("""{"error":{"code":"server_not_running","message":"no herdr server is running"}}""");

        act.Should().Throw<HerdrException>().Which.Kind.Should().Be(HerdrErrorKind.NotRunning);
    }

    [Fact]
    public void Parse_SkipsEntriesThatAreNotObjects() {
        var agents = HerdrAgentListParser.Parse("""{"result":{"agents":["w1:p1",null,{"pane_id":"w1:p2","state_change_seq":"x","agent_session":"s"}]}}""");

        var agent = agents.Should().ContainSingle().Subject;
        agent.PaneId.Should().Be("w1:p2");
        agent.StateSeq.Should().Be(0);
        agent.AgentSessionId.Should().BeEmpty();
    }

    [Fact]
    public void ParseCreatedRootPaneId_WithoutPane_RaisesInvalidResponse() {
        var act = () => HerdrAgentListParser.ParseCreatedRootPaneId("""{"result":{"tab":{}}}""");

        act.Should().Throw<HerdrException>().Which.Message.Should().Be("herdr no devolvió el panel de la pestaña creada");
    }
}

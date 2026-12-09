using TirNaNog.Core;

namespace TirNaNog.Tests;

/// <summary>Tests für StateMachine: jeder erlaubte und jeder verbotene Übergang aus Vertrag 0003.</summary>
public sealed class StateMachineTests
{
    private static readonly SessionState[] All = Enum.GetValues<SessionState>();

    /// <summary>Die Tabelle aus dem Vertrag, wörtlich. Alles, was hier nicht steht, ist verboten.</summary>
    private static readonly Dictionary<SessionState, SessionState[]> Allowed = new()
    {
        [SessionState.Starting] = [SessionState.Idle, SessionState.Working, SessionState.Blocked, SessionState.Exited, SessionState.Failed],
        [SessionState.Idle] = [SessionState.Working, SessionState.Blocked, SessionState.Exited, SessionState.Failed],
        [SessionState.Working] = [SessionState.Blocked, SessionState.Done, SessionState.Idle, SessionState.Exited, SessionState.Failed],
        [SessionState.Blocked] = [SessionState.Working, SessionState.Done, SessionState.Idle, SessionState.Exited, SessionState.Failed],
        [SessionState.Done] = [SessionState.Idle, SessionState.Working, SessionState.Blocked, SessionState.Exited, SessionState.Failed],
        [SessionState.Exited] = [],
        [SessionState.Failed] = [],
    };

    public static TheoryData<SessionState, SessionState, bool> Transitions()
    {
        var data = new TheoryData<SessionState, SessionState, bool>();
        foreach (var from in All)
        {
            foreach (var to in All)
            {
                data.Add(from, to, Allowed[from].Contains(to));
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Transitions))]
    public void Transition_is_allowed_exactly_as_in_the_contract(SessionState from, SessionState to, bool allowed)
    {
        StateMachine.CanTransition(from, to).ShouldBe(allowed);
    }

    [Fact]
    public void Every_state_is_in_the_table()
    {
        Allowed.Keys.ShouldBe(All, ignoreOrder: true);
    }

    [Theory]
    [InlineData(SessionState.Exited, true)]
    [InlineData(SessionState.Failed, true)]
    [InlineData(SessionState.Done, false)]
    [InlineData(SessionState.Idle, false)]
    public void Only_exited_and_failed_are_final(SessionState state, bool final)
    {
        StateMachine.IsFinal(state).ShouldBe(final);
    }

    [Theory]
    [InlineData(SessionState.Blocked, true)]
    [InlineData(SessionState.Done, true)]
    [InlineData(SessionState.Working, false)]
    [InlineData(SessionState.Idle, false)]
    [InlineData(SessionState.Failed, false)]
    public void Only_blocked_and_done_need_attention(SessionState state, bool attention)
    {
        StateMachine.NeedsAttention(state).ShouldBe(attention);
    }
}

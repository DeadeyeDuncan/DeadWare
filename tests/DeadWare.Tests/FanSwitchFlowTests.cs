using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class FanSwitchFlowTests
{
    static readonly LightingConflict ICue=new(ConflictKind.ICue,"iCUE is running.",true);
    static HostState State(string fansState,string? problem=null,string? detail=null,HostStatus status=HostStatus.Running,bool box=true,LightingConflict[]? conflicts=null)
    {
        var devices=box?new List<DeviceView>{new("nodepro","Corsair Lighting Node Pro",4,PaintKind.Direct,null,null,false,[],Fans:FanRoutes.OpenRgb)}:new List<DeviceView>();
        return new HostState(status,"",false,conflicts??[],devices,new LightingSettings(),Fans:new FanView(fansState,Problem:problem,ProblemDetail:detail));
    }

    [Fact] public void Switching_on_asks_first()
    {
        var show=new FanSwitchFlow().Click(State("off"),true);
        Assert.True(show.Ask);Assert.Equal(FanSend.None,show.Send);Assert.True(show.On);Assert.False(show.Enabled);Assert.Null(show.Red);
    }
    [Fact] public void A_known_blocker_shows_the_red_line_and_no_dialog()
    {
        var show=new FanSwitchFlow().Click(State("off",conflicts:[ICue]),true);
        Assert.Equal("DeadWare can't take the front fans yet: iCUE is running. See below for what to do, then try again.",show.Red);
        Assert.False(show.Ask);Assert.False(show.On);Assert.Equal(FanSend.None,show.Send);
    }
    [Fact] public void Several_blockers_come_in_the_design_order_and_a_blocking_conflict_makes_no_lighting_line()
    {
        var dead=new LightingConflict(ConflictKind.DeadLight,"DeadLight is running.",true);
        var show=new FanSwitchFlow().Click(State("off",status:HostStatus.Blocked,box:false,conflicts:[dead,ICue]),true);
        Assert.Equal("DeadWare can't take the front fans yet: iCUE is running, and DeadLight is running. See below for what to do, then try again.",show.Red);
    }
    [Fact] public void Lighting_not_running_is_named_when_no_conflict_says_why()
    {
        var show=new FanSwitchFlow().Click(State("off",status:HostStatus.OpenRgbFailed,box:false),true);
        Assert.Equal("DeadWare can't take the front fans yet: lighting is not running. See below for what to do, then try again.",show.Red);
        Assert.False(show.Ask);
    }
    [Fact] public void A_missing_box_is_named_while_lighting_runs()
    {
        var show=new FanSwitchFlow().Click(State("off",box:false),true);
        Assert.Equal("DeadWare can't take the front fans yet: the fans' box was not found. See below for what to do, then try again.",show.Red);
        Assert.False(show.Ask);
    }
    [Fact] public void Two_boxes_are_not_called_missing_and_the_request_goes_to_the_host()
    {
        var two=new HostState(HostStatus.Running,"",false,[],
            [new("serial-a|loc-a","Corsair Lighting Node Pro",4,PaintKind.Direct,null,null,false,[]),new("serial-b|loc-b","Corsair Lighting Node Pro",4,PaintKind.Direct,null,null,false,[])],
            new LightingSettings(),Fans:new FanView("off"));
        var show=new FanSwitchFlow().Click(two,true);
        Assert.True(show.Ask);Assert.Null(show.Red);
    }
    [Fact] public void A_legacy_service_counts_as_the_service_though_it_does_not_block_lighting()
    {
        var legacy=new LightingConflict(ConflictKind.LegacyCorsairService,"The Corsair service.",false);
        var show=new FanSwitchFlow().Click(State("off",conflicts:[legacy]),true);
        Assert.Equal("DeadWare can't take the front fans yet: the Corsair service is running. See below for what to do, then try again.",show.Red);
    }
    [Fact] public void Cancel_sends_nothing()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);
        var show=flow.Answer(off,false);
        Assert.False(show.On);Assert.True(show.Enabled);Assert.Equal(FanSend.None,show.Send);Assert.Null(show.Red);Assert.False(show.Ask);
    }
    [Fact] public void An_answer_with_no_question_sends_nothing()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        Assert.Equal(FanSend.None,flow.Answer(off,true).Send);
    }
    [Fact] public void Drive_sends_driven_and_a_refusal_shows()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);
        var drive=flow.Answer(off,true);
        Assert.Equal(FanSend.Driven,drive.Send);Assert.True(drive.On);Assert.False(drive.Enabled);Assert.False(drive.Ask);
        var shown=flow.Reply(off,false,"hub busy");
        Assert.Equal("DeadWare is still switching. Try again in a moment.",shown.Red);
        Assert.False(shown.On);Assert.True(shown.Enabled);Assert.Equal(FanSend.None,shown.Send);
    }
    [Fact] public void The_blocked_sentence_comes_back_as_the_refusal_text()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);flow.Answer(off,true);
        string blocked=FanTexts.Blocked([(FanReasons.CorsairProgram,"CorsairHID")]);
        Assert.Equal(blocked,flow.Reply(off,false,blocked).Red);
    }
    [Fact] public void An_accepted_drive_goes_idle_and_a_reply_with_no_words_says_so()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);flow.Answer(off,true);
        var accepted=flow.Reply(off,true,null);
        Assert.Null(accepted.Red);Assert.True(accepted.Enabled);
        var other=new FanSwitchFlow();
        other.Click(off,true);other.Answer(off,true);
        Assert.Equal("The lighting helper isn't connected.",other.Reply(off,false,null).Red);
    }
    [Fact] public void Switching_off_sends_openrgb_with_no_dialog()
    {
        var show=new FanSwitchFlow().Click(State("driving"),false);
        Assert.Equal(FanSend.OpenRgb,show.Send);Assert.False(show.Ask);Assert.False(show.On);Assert.False(show.Enabled);
    }
    [Fact] public void Switching_off_while_let_go_sends_openrgb_too()
    {
        Assert.Equal(FanSend.OpenRgb,new FanSwitchFlow().Click(State("letGo"),false).Send);
    }
    [Fact] public void A_refused_switch_off_shows_its_line_and_puts_the_switch_back_on()
    {
        var flow=new FanSwitchFlow();var driving=State("driving");
        flow.Click(driving,false);
        var shown=flow.Reply(driving,false,"hub busy");
        Assert.Equal("DeadWare is still switching. Try again in a moment.",shown.Red);
        Assert.True(shown.On);Assert.True(shown.Enabled);
        Assert.True(flow.Look(State("switching")).On);
    }
    [Fact] public void A_request_nobody_answered_is_taken_as_accepted()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);flow.Answer(off,true);
        var shown=flow.Reply(off,false,"The lighting helper didn't answer.");
        Assert.Null(shown.Red);
        Assert.True(flow.Look(State("switching")).On);
    }
    [Fact] public void An_accepted_switch_on_stays_on_while_the_state_still_says_off()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);flow.Answer(off,true);
        Assert.True(flow.Reply(off,true,null).On);
    }
    [Fact] public void The_wait_for_the_switch_ends_once_the_state_moves()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);flow.Answer(off,true);flow.Reply(off,true,null);
        var waiting=flow.Look(off);
        Assert.True(waiting.On);Assert.True(waiting.Enabled);Assert.Null(waiting.Red);Assert.False(waiting.Ask);Assert.Equal(FanSend.None,waiting.Send);
        Assert.True(flow.Look(State("switching")).On);
        Assert.True(flow.Look(State("driving")).On);
        // The host failed later and the state went back to off: the switch follows it.
        var failed=flow.Look(State("off",problem:FanReasons.ICue));
        Assert.False(failed.On);Assert.True(failed.Enabled);Assert.NotNull(failed.Red);
    }
    [Fact] public void A_missing_state_ends_the_wait_too()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);flow.Answer(off,true);flow.Reply(off,true,null);
        Assert.False(flow.Look(null).On);
        Assert.False(flow.Look(off).On);
    }
    [Fact] public void A_click_while_waiting_ends_the_wait_and_sends_nothing()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);flow.Answer(off,true);flow.Reply(off,true,null);
        var back=flow.Click(off,false);
        Assert.False(back.On);Assert.True(back.Enabled);Assert.Equal(FanSend.None,back.Send);Assert.False(back.Ask);
        Assert.False(flow.Look(off).On);
    }
    [Fact] public void A_request_nobody_answered_waits_like_an_accepted_one()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);flow.Answer(off,true);
        var shown=flow.Reply(off,false,HubSwitchFlow.NoAnswerText);
        Assert.True(shown.On);Assert.Null(shown.Red);
        Assert.True(flow.Look(off).On);
    }
    [Fact] public void A_refused_switch_on_does_not_wait()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);flow.Answer(off,true);
        var shown=flow.Reply(off,false,"hub busy");
        Assert.False(shown.On);Assert.NotNull(shown.Red);
        Assert.False(flow.Look(off).On);
    }
    [Fact] public void A_take_over_that_did_not_finish_shows_why_until_the_next_click()
    {
        var flow=new FanSwitchFlow();var off=State("off",problem:FanReasons.ICue);
        Assert.Equal("The take-over did not finish (iCUE is running). The switch is off and the fans stay with OpenRGB.",flow.Look(off).Red);
        Assert.Null(flow.Click(off,true).Red);
    }
    [Fact] public void The_switch_shows_where_it_is_heading_while_switching()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);flow.Answer(off,true);flow.Reply(off,true,null);
        var heading=flow.Look(State("switching"));
        Assert.True(heading.On);Assert.False(heading.Enabled);
        var back=new FanSwitchFlow();var driving=State("driving");
        back.Click(driving,false);back.Reply(driving,true,null);
        var leaving=back.Look(State("switching"));
        Assert.False(leaving.On);Assert.False(leaving.Enabled);
    }
    [Fact] public void The_switch_waits_out_of_reach_while_the_dialog_is_up()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);
        var shown=flow.Look(off);
        Assert.True(shown.On);Assert.False(shown.Enabled);Assert.Null(shown.Red);Assert.False(shown.Ask);Assert.Equal(FanSend.None,shown.Send);
    }
    [Fact] public void A_second_click_while_the_dialog_is_up_asks_nothing()
    {
        var flow=new FanSwitchFlow();var off=State("off");
        flow.Click(off,true);
        var again=flow.Click(off,true);
        Assert.False(again.Ask);Assert.Equal(FanSend.None,again.Send);
    }
    [Fact] public void A_click_on_a_switching_or_missing_state_does_nothing()
    {
        Assert.Equal(new FanSwitchShow(false,false,null),new FanSwitchFlow().Click(null,true));
        var show=new FanSwitchFlow().Click(State("switching"),true);
        Assert.False(show.Ask);Assert.Equal(FanSend.None,show.Send);
    }
    [Theory]
    [InlineData("off",false,true)]
    [InlineData("driving",true,true)]
    [InlineData("letGo",true,true)]
    [InlineData("switching",false,false)]
    public void The_switch_follows_the_state(string state,bool on,bool enabled)
    {
        var show=new FanSwitchFlow().Look(State(state));
        Assert.Equal(on,show.On);Assert.Equal(enabled,show.Enabled);
    }
    [Fact] public void No_state_means_off_and_disabled()
    {
        var show=new FanSwitchFlow().Look(null);
        Assert.False(show.On);Assert.False(show.Enabled);Assert.Null(show.Red);
    }
    [Fact] public void A_state_from_a_host_that_does_not_know_the_fans_is_off_and_disabled()
    {
        var show=new FanSwitchFlow().Look(new HostState(HostStatus.Running,"",false,[],[],new LightingSettings()));
        Assert.False(show.On);Assert.False(show.Enabled);
    }
}

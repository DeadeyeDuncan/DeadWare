using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class FanSettingRulesTests
{
    static FanSetting Every=>FanEffectCatalogue.Find("firstLight")!.Settings.Single(s=>s.Key=="every");
    static FanSetting Dir=>FanEffectCatalogue.Find("firstLight")!.Settings.Single(s=>s.Key=="dir");

    [Fact] public void Every_shows_only_while_plays_is_again_and_again()
    {
        Assert.True(FanSettingRules.IsShown(Every,new Dictionary<string,string>{["play"]="again"}));
        Assert.False(FanSettingRules.IsShown(Every,new Dictionary<string,string>{["play"]="once"}));
        Assert.False(FanSettingRules.IsShown(Every,new Dictionary<string,string>()));
        Assert.False(FanSettingRules.IsShown(Every,new Dictionary<string,string>{["dir"]="again"}));
    }
    [Fact] public void A_setting_without_a_rule_always_shows()
    {
        Assert.True(FanSettingRules.IsShown(Dir,new Dictionary<string,string>()));
        Assert.True(FanSettingRules.IsShown(Dir,new Dictionary<string,string>{["play"]="once"}));
    }
    [Fact] public void A_rule_without_an_equals_sign_never_shows()
    {
        Assert.False(FanSettingRules.IsShown(Dir with{ShownWith="play"},new Dictionary<string,string>{["play"]="again"}));
        Assert.False(FanSettingRules.IsShown(Dir with{ShownWith="=again"},new Dictionary<string,string>{[""]="again"}));
    }
}

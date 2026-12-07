namespace DeadWare.Core;

// Which of an effect's settings the window shows for the values it shows now: a setting with ShownWith "key=value" only while that key has that value.
public static class FanSettingRules
{
    public static bool IsShown(FanSetting setting,IReadOnlyDictionary<string,string> values)
    {
        if(setting.ShownWith is not{} rule) return true;
        var cut=rule.IndexOf('=');
        return cut>0&&values.TryGetValue(rule[..cut],out var value)&&value==rule[(cut+1)..];
    }
}

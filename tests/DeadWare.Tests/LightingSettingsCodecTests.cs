using DeadWare.Core;
using Xunit;

namespace DeadWare.Tests;

public class LightingSettingsCodecTests
{
    [Fact]
    public void Read_of_empty_object_gives_defaults()
    {
        var r = LightingSettingsCodec.Read("{}");
        Assert.True(r.Settings.LightsOn);
        Assert.Equal(100, r.Settings.Brightness);
        Assert.Equal("#4682B4", r.Settings.DefaultColor);
        Assert.Null(r.Error);
        Assert.False(r.Quarantine);
    }

    [Fact]
    public void Write_then_Read_round_trips()
    {
        var s = new LightingSettings { LightsOn = false, Brightness = 40, DefaultColor = "#112233" };
        s.ZoneColors["gpu:fan"] = new ZoneColorEntry { Color = "#FF0000", ZoneName = "Fan" };
        var r = LightingSettingsCodec.Read(LightingSettingsCodec.Write(s));
        Assert.False(r.Quarantine);
        Assert.False(r.Settings.LightsOn);
        Assert.Equal(40, r.Settings.Brightness);
        Assert.Equal("#112233", r.Settings.DefaultColor);
        var e = Assert.Single(r.Settings.ZoneColors);
        Assert.Equal("gpu:fan", e.Key);
        Assert.Equal("#FF0000", e.Value.Color);
        Assert.Equal("Fan", e.Value.ZoneName);
    }

    [Fact]
    public void Unparseable_json_asks_for_quarantine()
    {
        var r = LightingSettingsCodec.Read("{");
        Assert.True(r.Quarantine);
        Assert.NotNull(r.Error);
        Assert.Equal(100, r.Settings.Brightness);
    }

    [Fact]
    public void Out_of_range_brightness_asks_for_quarantine() => Assert.True(LightingSettingsCodec.Read("{\"Brightness\":101}").Quarantine);

    [Fact]
    public void Bad_colour_asks_for_quarantine() => Assert.True(LightingSettingsCodec.Read("{\"DefaultColor\":\"#12345G\"}").Quarantine);

    [Fact]
    public void Too_many_zone_entries_asks_for_quarantine()
    {
        var s = new LightingSettings();
        for (int i = 0; i < LightingSettingsCodec.MaxZoneEntries + 1; i++) s.ZoneColors["z" + i] = new ZoneColorEntry();
        var json = System.Text.Json.JsonSerializer.Serialize(s);
        Assert.True(LightingSettingsCodec.Read(json).Quarantine);
    }

    [Fact]
    public void Overlong_key_asks_for_quarantine()
    {
        var s = new LightingSettings();
        s.ZoneColors[new string('k', LightingSettingsCodec.MaxKeyLength + 1)] = new ZoneColorEntry();
        var json = System.Text.Json.JsonSerializer.Serialize(s);
        Assert.True(LightingSettingsCodec.Read(json).Quarantine);
    }

    // Task 2 boundaries: the comparisons are pinned at the edge, since a slip would quarantine a user's valid file and reset it to defaults.
    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void Brightness_at_either_end_is_accepted(int brightness)
    {
        var r = LightingSettingsCodec.Read($"{{\"Brightness\":{brightness}}}");
        Assert.False(r.Quarantine);
        Assert.Equal(brightness, r.Settings.Brightness);
    }

    [Fact]
    public void Exactly_the_maximum_number_of_zone_entries_is_accepted()
    {
        var s = new LightingSettings();
        for (int i = 0; i < LightingSettingsCodec.MaxZoneEntries; i++) s.ZoneColors["z" + i] = new ZoneColorEntry();
        for (int i = 0; i < LightingSettingsCodec.MaxZoneEntries; i++) s.HardwareModes["d" + i] = "Rainbow Wave";
        var r = LightingSettingsCodec.Read(System.Text.Json.JsonSerializer.Serialize(s));
        Assert.False(r.Quarantine);
        Assert.Equal(LightingSettingsCodec.MaxZoneEntries, r.Settings.ZoneColors.Count);
        Assert.Equal(LightingSettingsCodec.MaxZoneEntries, r.Settings.HardwareModes.Count);
    }

    [Fact]
    public void Keys_and_names_of_the_maximum_length_are_accepted()
    {
        var s = new LightingSettings();
        var longest = new string('k', LightingSettingsCodec.MaxKeyLength);
        s.ZoneColors[longest] = new ZoneColorEntry { ZoneName = new string('n', LightingSettingsCodec.MaxKeyLength) };
        s.HardwareModes[longest] = new string('m', LightingSettingsCodec.MaxKeyLength);
        Assert.False(LightingSettingsCodec.Read(System.Text.Json.JsonSerializer.Serialize(s)).Quarantine);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("1234567")]
    [InlineData("#12345G")]
    public void Rgb_parse_refuses_anything_but_hash_and_six_hex_digits(string? text)
    {
        Assert.False(Rgb.TryParse(text, out var c));
        Assert.Equal(default, c);
    }

    [Fact]
    public void Write_refuses_invalid_settings() => Assert.Throws<InvalidDataException>(() => LightingSettingsCodec.Write(new LightingSettings { Brightness = -1 }));

    // Ruling AS / Task 2: Version 1 is this build's format. 0 or less is invalid and is quarantined; a newer file is a later DeadWare's,
    // read as far as this build understands it but never rewritten or set aside.
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Version_below_one_asks_for_quarantine(int version) => Assert.True(LightingSettingsCodec.Read($"{{\"Version\":{version}}}").Quarantine);

    [Fact]
    public void Newer_version_loads_what_it_can_without_quarantine()
    {
        var r = LightingSettingsCodec.Read("{\"Version\":7,\"Brightness\":40,\"Effect\":{\"Name\":\"Wave\"}}");
        Assert.True(r.Newer);
        Assert.False(r.Quarantine);
        Assert.Equal(40, r.Settings.Brightness);
        Assert.Equal(7, r.Settings.Version);
    }

    [Fact]
    public void Newer_version_this_build_cannot_validate_loads_defaults_and_is_not_quarantined()
    {
        var r = LightingSettingsCodec.Read("{\"Version\":7,\"Brightness\":150}");
        Assert.True(r.Newer);
        Assert.False(r.Quarantine);
        Assert.Equal(100, r.Settings.Brightness);
        Assert.NotNull(r.Error);
    }

    [Fact]
    public void Current_version_is_not_newer() => Assert.False(LightingSettingsCodec.Read("{\"Version\":1}").Newer);

    [Fact]
    public void Write_refuses_a_newer_version() => Assert.Throws<InvalidDataException>(() => LightingSettingsCodec.Write(new LightingSettings { Version = LightingSettings.CurrentVersion + 1 }));

    [Fact]
    public void Rgb_scale_rounds()
    {
        var c = new Rgb(70, 130, 180);
        Assert.Equal(new Rgb(35, 65, 90), c.Scale(50));
        Assert.Equal(Rgb.Black, c.Scale(0));
        Assert.Equal(c, c.Scale(150));
    }

    [Fact]
    public void Rgb_parse_and_format()
    {
        Assert.True(Rgb.TryParse("#4682b4", out var c));
        Assert.Equal("#4682B4", c.ToHex());
        Assert.False(Rgb.TryParse("4682B4", out _));
    }

    // F4 item 2 (whole-branch review D1, D12 and the false premise P76): settings whose written form, Write's indented JSON in UTF-8, would
    // be longer than MaxFileBytes are invalid, on every read and every write, so the host never saves a lighting.json that its next start
    // would set aside unread. Both sides of the boundary, to the byte.
    const string TooLargeError = "Lighting settings would be larger than 1 MiB when saved.";

    // The written form as Write makes it, measured in UTF-8.
    static long Written(LightingSettings s) => System.Text.Encoding.UTF8.GetByteCount(System.Text.Json.JsonSerializer.Serialize(s, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));

    // Valid settings whose written form is exactly bytes long: zone entries with names of the longest length, then names shortened by the
    // bytes left over, one character (and so one byte) at a time.
    static LightingSettings OfWrittenSize(long bytes)
    {
        static LightingSettings With(int count)
        {
            var s = new LightingSettings();
            for (int i = 0; i < count; i++) s.ZoneColors[$"zone-{i:D5}"] = new ZoneColorEntry { Color = "#FF0000", ZoneName = new string('n', LightingSettingsCodec.MaxKeyLength) };
            return s;
        }
        long one = Written(With(1)), each = Written(With(2)) - one;
        var settings = With((int)Math.Ceiling((bytes - (one - each)) / (double)each));
        var over = Written(settings) - bytes;
        foreach (var entry in settings.ZoneColors.Values)
        {
            var cut = (int)Math.Min(over, entry.ZoneName.Length);
            entry.ZoneName = entry.ZoneName[cut..];
            if ((over -= cut) == 0) break;
        }
        Assert.Equal(bytes, Written(settings));
        Assert.True(settings.ZoneColors.Count <= LightingSettingsCodec.MaxZoneEntries);
        return settings;
    }

    [Fact]
    public void Settings_written_at_exactly_1_MiB_are_valid()
    {
        var s = OfWrittenSize(LightingSettingsCodec.MaxFileBytes);
        Assert.Null(LightingSettingsCodec.Validate(s));
        var json = LightingSettingsCodec.Write(s);
        Assert.Equal(LightingSettingsCodec.MaxFileBytes, System.Text.Encoding.UTF8.GetByteCount(json));
        var r = LightingSettingsCodec.Read(json);
        Assert.False(r.Quarantine);
        Assert.Equal(s.ZoneColors.Count, r.Settings.ZoneColors.Count);
    }

    [Fact]
    public void Settings_written_one_byte_over_1_MiB_are_refused_on_write_and_set_aside_on_read()
    {
        var s = OfWrittenSize(LightingSettingsCodec.MaxFileBytes + 1);
        Assert.Equal(TooLargeError, LightingSettingsCodec.Validate(s));
        Assert.Equal(TooLargeError, Assert.Throws<InvalidDataException>(() => LightingSettingsCodec.Write(s)).Message);
        // The same settings as compact JSON, as a hand-edited file might hold them, are under 1 MiB, yet they count as invalid at load,
        // since every read validates and the next change would write them over the cap.
        var compact = System.Text.Json.JsonSerializer.Serialize(s);
        Assert.True(compact.Length < LightingSettingsCodec.MaxFileBytes);
        var r = LightingSettingsCodec.Read(compact);
        Assert.True(r.Quarantine);
        Assert.Equal(TooLargeError, r.Error);
        Assert.Empty(r.Settings.ZoneColors);
    }

    [Fact] public void A_file_without_effect_or_layout_gets_static_and_an_empty_layout()
    {
        var r=LightingSettingsCodec.Read("""{"Version":1,"LightsOn":true,"Brightness":80,"DefaultColor":"#112233","ZoneColors":{},"HardwareModes":{}}""");
        Assert.Null(r.Error);Assert.Equal("Static",r.Settings.Effect.Kind);Assert.Empty(r.Settings.Layout.Zones);Assert.Equal(DeskShape.LLeft,DeskLayouts.ShapeOf(r.Settings.Layout));
    }
    [Fact] public void Null_effect_and_layout_read_as_defaults()
    {
        var r=LightingSettingsCodec.Read("""{"Version":1,"Brightness":80,"DefaultColor":"#112233","ZoneColors":{},"HardwareModes":{},"Effect":null,"Layout":null}""");
        Assert.Null(r.Error);Assert.NotNull(r.Settings.Effect);Assert.NotNull(r.Settings.Layout);
    }
    [Fact] public void An_unknown_effect_and_out_of_range_numbers_keep_the_file()
    {
        var r=LightingSettingsCodec.Read("""{"Version":1,"Brightness":80,"DefaultColor":"#112233","ZoneColors":{},"HardwareModes":{},"Effect":{"Kind":"Plasma","Wave":{"Speed":500,"AngleDeg":725,"Spread":-1,"Colors":[]}}}""");
        Assert.False(r.Quarantine);Assert.Equal("Static",r.Settings.Effect.Kind);Assert.Equal(100,r.Settings.Effect.Wave.Speed);Assert.Equal(5,r.Settings.Effect.Wave.AngleDeg);Assert.Equal("#112233",r.Settings.DefaultColor);
    }
    [Theory]
    [InlineData("""{"Kind":"Wave","Wave":{"Colors":["red"]}}""")]
    [InlineData("""{"Kind":"Wave","Wave":{"Colors":["#112233","#112233","#112233","#112233","#112233","#112233","#112233","#112233","#112233"]}}""")]
    [InlineData("""{"Kind":"Wave","Wave":{"Speed":"fast"}}""")]
    public void A_malformed_effect_sets_the_file_aside(string effect)=>Assert.True(LightingSettingsCodec.Read("""{"Version":1,"Brightness":80,"DefaultColor":"#112233","ZoneColors":{},"HardwareModes":{},"Effect":"""+effect+"}").Quarantine);
    [Fact] public void A_layout_point_outside_the_square_sets_the_file_aside()=>Assert.True(LightingSettingsCodec.Read("""{"Version":1,"Brightness":80,"DefaultColor":"#112233","ZoneColors":{},"HardwareModes":{},"Layout":{"Version":1,"Zones":{"a|1#0":{"X":2,"Y":0}},"Tower":{"At":{"X":0.1,"Y":0.3},"Members":[],"Excluded":[]},"Desk":[],"Unplaced":[]}}""").Quarantine);
    [Fact] public void Effect_and_layout_round_trip()
    {
        var s=new LightingSettings{Effect=new(){Kind="Wave",Wave=new(){Speed=70,AngleDeg=135,Spread=20,Colors={"#FF0000","#0000FF"}}}};
        s.Layout.Zones["a|1#0"]=new(0.25,0.75);s.Layout.Tower.Members.Add("a|1");s.Layout.Unplaced.Add("b|2");
        var back=LightingSettingsCodec.Read(LightingSettingsCodec.Write(s)).Settings;
        Assert.Equal("Wave",back.Effect.Kind);Assert.Equal(135,back.Effect.Wave.AngleDeg);Assert.Equal(new[]{"#FF0000","#0000FF"},back.Effect.Wave.Colors);
        Assert.Equal(new DeskPoint(0.25,0.75),back.Layout.Zones["a|1#0"]);Assert.Equal(new[]{"a|1"},back.Layout.Tower.Members);Assert.Equal(new[]{"b|2"},back.Layout.Unplaced);
    }
    [Fact] public void A_layout_picture_round_trips_and_a_file_without_the_member_reads_as_null()
    {
        var s=new LightingSettings();s.Layout.Picture="b650m-link-hub";
        Assert.Equal("b650m-link-hub",LightingSettingsCodec.Read(LightingSettingsCodec.Write(s)).Settings.Layout.Picture);
        var r=LightingSettingsCodec.Read("""{"Version":1,"Brightness":80,"DefaultColor":"#112233","ZoneColors":{},"HardwareModes":{},"Layout":{"Version":1,"Zones":{},"Tower":{"At":{"X":0.1,"Y":0.3},"Members":[],"Excluded":[]},"Desk":[],"Unplaced":[]}}""");
        Assert.False(r.Quarantine);Assert.Null(r.Settings.Layout.Picture);
    }
    [Fact] public void Write_refuses_an_invalid_effect()=>Assert.Throws<InvalidDataException>(()=>LightingSettingsCodec.Write(new LightingSettings{Effect=new(){Kind="Plasma"}}));
    [Fact] public void A_newer_file_with_another_layout_shape_is_kept()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"DefaultColor":"#112233","Effect":"Plasma","Layout":{"Desk":"L"}}""");
        Assert.True(r.Newer);Assert.False(r.Quarantine);Assert.Equal(40,r.Settings.Brightness);Assert.Equal("Static",r.Settings.Effect.Kind);Assert.Empty(r.Settings.Layout.Zones);
    }
    [Fact] public void A_newer_file_with_a_wrong_typed_brightness_is_kept_on_defaults()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":"high"}""");
        Assert.True(r.Newer);Assert.False(r.Quarantine);Assert.NotNull(r.Error);Assert.Equal(100,r.Settings.Brightness);
    }
    [Fact] public void A_newer_file_whose_zone_colours_became_a_list_is_kept_on_defaults()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"ZoneColors":[]}""");
        Assert.True(r.Newer);Assert.False(r.Quarantine);Assert.NotNull(r.Error);Assert.Equal(100,r.Settings.Brightness);
    }
    [Fact] public void A_newer_file_with_a_layout_this_build_refuses_keeps_the_rest()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":80,"DefaultColor":"#112233","ZoneColors":{"a|1#0":{"Color":"#010203","ZoneName":"Z"}},"HardwareModes":{},"Layout":{"Version":2,"Zones":{},"Tower":{"At":{"X":0.1,"Y":0.3},"Members":[],"Excluded":[]},"Desk":[],"Unplaced":[]}}""");
        Assert.True(r.Newer);Assert.False(r.Quarantine);Assert.Equal(80,r.Settings.Brightness);Assert.Equal("#010203",r.Settings.ZoneColors["a|1#0"].Color);
        Assert.Equal(1,r.Settings.Layout.Version);Assert.Equal(DeskShape.LLeft,DeskLayouts.ShapeOf(r.Settings.Layout));Assert.Equal(new DeskPoint(0.14,0.3),r.Settings.Layout.Tower.At);
    }
    [Fact] public void A_newer_file_with_nine_wave_colours_keeps_the_rest()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":80,"DefaultColor":"#112233","ZoneColors":{},"HardwareModes":{},"Effect":{"Kind":"Wave","Wave":{"Colors":["#112233","#112233","#112233","#112233","#112233","#112233","#112233","#112233","#112233"]}}}""");
        Assert.True(r.Newer);Assert.False(r.Quarantine);Assert.Equal(80,r.Settings.Brightness);Assert.Equal("Static",r.Settings.Effect.Kind);Assert.Empty(r.Settings.Effect.Wave.Colors);
    }
    [Fact] public void A_current_file_with_a_layout_version_this_build_refuses_is_still_set_aside()=>Assert.True(LightingSettingsCodec.Read("""{"Version":1,"Brightness":80,"DefaultColor":"#112233","ZoneColors":{},"HardwareModes":{},"Layout":{"Version":2,"Zones":{},"Tower":{"At":{"X":0.1,"Y":0.3},"Members":[],"Excluded":[]},"Desk":[],"Unplaced":[]}}""").Quarantine);

    [Fact]
    public void A_tuned_file_is_written_as_version_2_and_read_back()
    {
        var s=new LightingSettings();
        s.Devices["k|1"]=new DeviceTuning{Brightness=70,Correction=new(){R=100,G=88,B=112},Mode=new(){Kind="wave",Speed=55}};
        var r=LightingSettingsCodec.Read(LightingSettingsCodec.Write(s));
        Assert.False(r.Newer);Assert.False(r.Quarantine);Assert.Null(r.Error);
        var t=r.Settings.Devices["k|1"];
        Assert.Equal(2,r.Settings.Version);Assert.Equal(70,t.Brightness);
        Assert.Equal(88,t.Correction!.G);Assert.Equal(112,t.Correction.B);Assert.Equal(100,t.Correction.R);
        Assert.Equal("wave",t.Mode!.Kind);Assert.Equal(55,t.Mode.Speed);
    }
    [Fact]
    public void An_untuned_file_is_written_as_version_1()
    {
        static int FileVersion(string json)=>System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("Version").GetInt32();
        Assert.Equal(1,FileVersion(LightingSettingsCodec.Write(new LightingSettings())));
        var r=LightingSettingsCodec.Read("""{"Version":2,"Devices":{"k":{"Brightness":70}}}""");
        Assert.Equal(2,r.Settings.Version);
        r.Settings.Devices.Clear();
        Assert.Equal(1,FileVersion(LightingSettingsCodec.Write(r.Settings)));
    }
    [Fact]
    public void A_version_1_file_loads_with_an_empty_table()
    {
        var r=LightingSettingsCodec.Read("""{"Version":1,"Brightness":40}""");
        Assert.Empty(r.Settings.Devices);Assert.False(r.Quarantine);Assert.False(r.Newer);
    }
    [Fact]
    public void A_null_table_is_defaulted()
    {
        var r=LightingSettingsCodec.Read("""{"Version":2,"Devices":null}""");
        Assert.NotNull(r.Settings.Devices);Assert.Empty(r.Settings.Devices);Assert.False(r.Quarantine);Assert.Null(r.Error);
    }
    [Fact]
    public void A_default_entry_is_dropped_on_read()
    {
        var r=LightingSettingsCodec.Read("""{"Version":2,"Devices":{"a":{"Brightness":100,"Correction":{"R":100,"G":100,"B":100}},"b":{"Brightness":70}}}""");
        Assert.DoesNotContain("a",r.Settings.Devices.Keys);Assert.Equal(70,r.Settings.Devices["b"].Brightness);
    }
    [Fact] public void Current_version_2_is_not_newer()=>Assert.False(LightingSettingsCodec.Read("""{"Version":2}""").Newer);
    [Fact]
    public void A_null_entry_is_quarantined_not_thrown()
    {
        var r=LightingSettingsCodec.Read("""{"Version":2,"Devices":{"k":null}}""");
        Assert.True(r.Quarantine);Assert.NotNull(r.Error);
    }
    [Fact]
    public void A_later_file_with_a_table_of_another_shape_is_still_read()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"Devices":7}""");
        Assert.True(r.Newer);Assert.False(r.Quarantine);Assert.Null(r.Error);Assert.Equal(40,r.Settings.Brightness);Assert.Empty(r.Settings.Devices);
    }
    [Fact]
    public void A_later_file_with_an_unknown_mode_keeps_its_other_settings()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"Devices":{"k":{"Mode":{"Kind":"fire"}}}}""");
        Assert.True(r.Newer);Assert.False(r.Quarantine);Assert.Equal(40,r.Settings.Brightness);Assert.Empty(r.Settings.Devices);
    }
    // Whole-branch review 1, D1: when only a later file's device table is refused, its desk effect and layout are kept.
    [Fact]
    public void A_later_file_with_an_unknown_mode_keeps_its_effect_and_layout()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"DefaultColor":"#112233","ZoneColors":{},"HardwareModes":{},"Effect":{"Kind":"Wave","Wave":{"Speed":70,"AngleDeg":135,"Spread":20,"Colors":["#FF0000","#0000FF"]}},"Layout":{"Version":1,"Zones":{"a|1#0":{"X":0.25,"Y":0.75}},"Tower":{"At":{"X":0.1,"Y":0.3},"Members":["a|1"],"Excluded":[]},"Desk":[],"Unplaced":[]},"Devices":{"k":{"Mode":{"Kind":"ripple"}}}}""");
        Assert.True(r.Newer);Assert.False(r.Quarantine);Assert.Null(r.Error);Assert.Equal(40,r.Settings.Brightness);Assert.Empty(r.Settings.Devices);
        Assert.Equal("Wave",r.Settings.Effect.Kind);Assert.Equal(135,r.Settings.Effect.Wave.AngleDeg);Assert.Equal(new[]{"#FF0000","#0000FF"},r.Settings.Effect.Wave.Colors);
        Assert.Equal(new DeskPoint(0.25,0.75),r.Settings.Layout.Zones["a|1#0"]);Assert.Equal(new[]{"a|1"},r.Settings.Layout.Tower.Members);
    }

    // Whole-branch review 1, D10: an empty device table isn't written. GoldenV019 is what 0.19.0 (commit 9de8dea) wrote for UntunedSettings,
    // taken by running that build's LightingSettingsCodec.Write; it uses the platform's line ending, as Write does.
    static LightingSettings UntunedSettings()
    {
        var s=new LightingSettings{LightsOn=false,Brightness=40,DefaultColor="#112233"};
        s.ZoneColors["gpu|1#0"]=new ZoneColorEntry{Color="#FF0000",ZoneName="Fan"};
        s.HardwareModes["node|2"]="Rainbow Wave";
        s.Effect=new(){Kind="Wave",Wave=new(){Speed=70,AngleDeg=135,Spread=20,Colors={"#FF0000","#0000FF"}}};
        s.Layout.Zones["gpu|1#0"]=new(0.25,0.75);
        return s;
    }
    const string GoldenV019="""
        {
          "Version": 1,
          "LightsOn": false,
          "Brightness": 40,
          "DefaultColor": "#112233",
          "ZoneColors": {
            "gpu|1#0": {
              "Color": "#FF0000",
              "ZoneName": "Fan"
            }
          },
          "HardwareModes": {
            "node|2": "Rainbow Wave"
          },
          "Effect": {
            "Kind": "Wave",
            "Wave": {
              "Speed": 70,
              "AngleDeg": 135,
              "Spread": 20,
              "Colors": [
                "#FF0000",
                "#0000FF"
              ]
            },
            "Breathing": {
              "Speed": 40,
              "AngleDeg": 0,
              "Spread": 50,
              "Colors": []
            },
            "Spectrum": {
              "Speed": 40,
              "AngleDeg": 0,
              "Spread": 50,
              "Colors": []
            }
          },
          "Layout": {
            "Version": 1,
            "Zones": {
              "gpu|1#0": {
                "X": 0.25,
                "Y": 0.75
              }
            },
            "Tower": {
              "At": {
                "X": 0.14,
                "Y": 0.3
              },
              "Members": [],
              "Excluded": []
            },
            "Desk": [
              {
                "X": 0.28,
                "Y": 0.55,
                "W": 0.67,
                "H": 0.35
              },
              {
                "X": 0.05,
                "Y": 0.15,
                "W": 0.23,
                "H": 0.75
              }
            ],
            "Unplaced": [],
            "Picture": null
          }
        }
        """;
    [Fact]
    public void An_untuned_file_is_written_as_0_19_0_wrote_it_and_reads_back_with_an_empty_table()
    {
        var golden=GoldenV019.ReplaceLineEndings(Environment.NewLine);
        Assert.Equal(golden,LightingSettingsCodec.Write(UntunedSettings()));
        var r=LightingSettingsCodec.Read(golden);
        Assert.Null(r.Error);Assert.False(r.Quarantine);Assert.NotNull(r.Settings.Devices);Assert.Empty(r.Settings.Devices);
        Assert.Equal(golden,LightingSettingsCodec.Write(r.Settings));
        // A table emptied in use goes back to the 0.19.0 form.
        var tuned=UntunedSettings();tuned.Devices["k|1"]=new DeviceTuning{Brightness=70};
        var back=LightingSettingsCodec.Read(LightingSettingsCodec.Write(tuned)).Settings;
        Assert.Equal(70,back.Devices["k|1"].Brightness);
        back.Devices.Clear();
        Assert.Equal(golden,LightingSettingsCodec.Write(back));
    }
    // A 0.19.0 file whose written form is exactly 1 MiB under 0.19.0's rules (Write's indented JSON, no Devices member) loads without being
    // set aside and is saved again to the same bytes.
    [Fact]
    public void A_0_19_0_file_at_the_1_MiB_cap_loads_and_saves_cleanly()
    {
        var plain=new System.Text.Json.JsonSerializerOptions{WriteIndented=true};
        string V019Form(LightingSettings s)
        {
            var o=System.Text.Json.JsonSerializer.SerializeToNode(s)!.AsObject();
            o.Remove("Devices");
            return o.ToJsonString(plain);
        }
        long Size(LightingSettings s)=>System.Text.Encoding.UTF8.GetByteCount(V019Form(s));
        static LightingSettings With(int count)
        {
            var s=new LightingSettings();
            for(int i=0;i<count;i++) s.ZoneColors[$"zone-{i:D5}"]=new ZoneColorEntry{Color="#FF0000",ZoneName=new string('n',LightingSettingsCodec.MaxKeyLength)};
            return s;
        }
        long one=Size(With(1)),each=Size(With(2))-one;
        var settings=With((int)Math.Ceiling((LightingSettingsCodec.MaxFileBytes-(one-each))/(double)each));
        var over=Size(settings)-LightingSettingsCodec.MaxFileBytes;
        foreach(var entry in settings.ZoneColors.Values)
        {
            var cut=(int)Math.Min(over,entry.ZoneName.Length);
            entry.ZoneName=entry.ZoneName[cut..];
            if((over-=cut)==0) break;
        }
        var file=V019Form(settings);
        Assert.Equal(LightingSettingsCodec.MaxFileBytes,System.Text.Encoding.UTF8.GetByteCount(file));
        Assert.DoesNotContain("\"Devices\"",file);
        var r=LightingSettingsCodec.Read(file);
        Assert.Null(r.Error);Assert.False(r.Quarantine);Assert.Equal(settings.ZoneColors.Count,r.Settings.ZoneColors.Count);
        Assert.Equal(file,LightingSettingsCodec.Write(r.Settings));
    }

    static string FileText(LightingSettings s)=>LightingSettingsCodec.Write(s);
    static LightingSettings PaintedSettings()
    {
        var s=new LightingSettings();
        var look=new DeviceLook{Name="Gaming",Mode=new(){Kind="wave",Speed=50},Keys=new(){[7]=new(){Name="Q",Color="#445566"}},Layers=[new(){Kind="fade"}]};
        s.Devices["k|1"]=new DeviceTuning
        {
            Keys=new(){[3]=new(){Name="W",Color="#112233"}},
            Layers=new[]{"color","effect","fade","ripple"}.Select(k=>new DeviceLayer{Kind=k,Lights=[new(){Index=3,Name="W"},new(){Index=4,Name="A"}]}).ToList(),
            Looks=[look],Look="Gaming",
        };
        return s;
    }
    [Fact]
    public void A_painted_file_is_written_as_version_3_and_read_back()
    {
        var s=PaintedSettings();
        var text=FileText(s);
        var r=LightingSettingsCodec.Read(text);
        Assert.False(r.Newer);Assert.False(r.Quarantine);Assert.Null(r.Error);
        Assert.Equal(3,r.Settings.Version);
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(s.Devices),System.Text.Json.JsonSerializer.Serialize(r.Settings.Devices));
        Assert.Equal("Gaming",r.Settings.Devices["k|1"].Look);Assert.Equal(4,r.Settings.Devices["k|1"].Layers!.Count);
        Assert.Equal(2,r.Settings.Devices["k|1"].Layers![0].Lights!.Count);Assert.Equal("#112233",r.Settings.Devices["k|1"].Keys![3].Color);
    }
    [Fact]
    public void Removing_the_last_paint_writes_version_2_again()
    {
        static int FileVersion(string json)=>System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("Version").GetInt32();
        var r=LightingSettingsCodec.Read(FileText(PaintedSettings()));
        var t=r.Settings.Devices["k|1"];t.Brightness=60;t.Keys=null;t.Layers=null;t.Looks=null;t.Look=null;
        Assert.Equal(2,FileVersion(LightingSettingsCodec.Write(r.Settings)));
    }
    [Fact]
    public void Removing_the_last_paint_writes_version_1_when_no_entry_is_left()
    {
        static int FileVersion(string json)=>System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("Version").GetInt32();
        var r=LightingSettingsCodec.Read(FileText(PaintedSettings()));
        r.Settings.Devices.Clear();
        Assert.Equal(1,FileVersion(LightingSettingsCodec.Write(r.Settings)));
    }
    [Fact]
    public void A_version_2_file_loads_unchanged()
    {
        var r=LightingSettingsCodec.Read("""{"Version":2,"Devices":{"k":{"Brightness":70,"Mode":{"Kind":"wave","Speed":55}}}}""");
        Assert.False(r.Newer);Assert.False(r.Quarantine);Assert.Null(r.Error);
        var t=r.Settings.Devices["k"];
        Assert.Equal(2,r.Settings.Version);Assert.Equal(70,t.Brightness);Assert.Equal(55,t.Mode!.Speed);
        Assert.Null(t.Keys);Assert.Null(t.Layers);Assert.Null(t.Looks);Assert.Null(t.Look);
    }
    [Fact]
    public void A_tuned_entry_without_paint_is_written_exactly_as_3a_wrote_it()
    {
        var s=new LightingSettings();
        s.Devices["k|1"]=new DeviceTuning{Brightness=70,Correction=new(){R=100,G=88,B=112},Mode=new(){Kind="wave",Speed=55}};
        var text=LightingSettingsCodec.Write(s).Replace("\r\n","\n");
        foreach(var name in new[]{"\"Keys\"","\"Layers\"","\"Looks\"","\"Look\""}) Assert.DoesNotContain(name,text);
        // 3a's text for the Devices member, captured from this settings table before 3b changed any production code
        const string golden="""
              "Devices": {
                "k|1": {
                  "Brightness": 70,
                  "Correction": {
                    "R": 100,
                    "G": 88,
                    "B": 112
                  },
                  "Mode": {
                    "Kind": "wave",
                    "Speed": 55
                  }
                }
              }
            }
            """;
        Assert.Equal(("  "+golden.TrimStart()).ReplaceLineEndings("\n"),text[text.IndexOf("  \"Devices\"",StringComparison.Ordinal)..].ReplaceLineEndings("\n"));
        Assert.Equal(2,System.Text.Json.JsonDocument.Parse(text).RootElement.GetProperty("Version").GetInt32());
    }
    [Fact]
    public void An_unknown_layer_kind_is_kept()
    {
        var r=LightingSettingsCodec.Read("""{"Version":3,"Devices":{"k":{"Layers":[{"Kind":"morrowind"}]}}}""");
        Assert.Null(r.Error);Assert.False(r.Quarantine);
        Assert.Equal("morrowind",r.Settings.Devices["k"].Layers![0].Kind);
        var again=LightingSettingsCodec.Read(LightingSettingsCodec.Write(r.Settings));
        Assert.Equal("morrowind",again.Settings.Devices["k"].Layers![0].Kind);Assert.Equal(3,again.Settings.Version);
    }
    [Fact]
    public void Current_version_3_is_not_newer()
    {
        var r=LightingSettingsCodec.Read("""{"Version":3,"Devices":{"k":{"Keys":{"3":{"Name":"W","Color":"#112233"}}}}}""");
        Assert.False(r.Newer);Assert.False(r.Quarantine);Assert.Null(r.Error);
        Assert.Equal("W",r.Settings.Devices["k"].Keys![3].Name);
    }
    [Fact]
    public void A_painted_table_over_the_size_cap_is_refused_on_write()
    {
        var s=new LightingSettings();
        // Two layers of 4096 lights with 128-character names are over 1 MiB once written, and every limit is met.
        DeviceLayer Big()=>new(){Lights=Enumerable.Range(0,4096).Select(i=>new LayerLight{Index=i,Name=new string('a',128)}).ToList()};
        s.Devices["k|1"]=new DeviceTuning{Looks=[new DeviceLook{Name="Look",Layers=[Big(),Big()]}]};
        Assert.Null(DeviceTunings.Validate(s));
        var ex=Assert.Throws<InvalidDataException>(()=>LightingSettingsCodec.Write(s));
        Assert.Equal("Lighting settings would be larger than 1 MiB when saved.",ex.Message);
        Assert.Equal("Lighting settings would be larger than 1 MiB when saved.",LightingSettingsCodec.Validate(s));
    }

    // Lighting step 4: Everyday and Mouse are written only while they differ from their defaults, so an untouched 0.21.0 file is byte for byte as before.
    [Fact]
    public void Defaults_for_everyday_and_mouse_are_not_written()
    {
        var json=LightingSettingsCodec.Write(new LightingSettings{Brightness=40});
        Assert.DoesNotContain("\"Everyday\"",json);Assert.DoesNotContain("\"Mouse\"",json);
        Assert.Contains("\"Version\": 1,",json);
    }
    [Fact]
    public void A_0_21_file_is_written_exactly_as_before()
    {
        const string v3="""
{
  "Version": 3,
  "LightsOn": false,
  "Brightness": 40,
  "DefaultColor": "#112233",
  "ZoneColors": {},
  "HardwareModes": {},
  "Effect": {
    "Kind": "Static",
    "Wave": {
      "Speed": 40,
      "AngleDeg": 0,
      "Spread": 50,
      "Colors": []
    },
    "Breathing": {
      "Speed": 40,
      "AngleDeg": 0,
      "Spread": 50,
      "Colors": []
    },
    "Spectrum": {
      "Speed": 40,
      "AngleDeg": 0,
      "Spread": 50,
      "Colors": []
    }
  },
  "Layout": {
    "Version": 1,
    "Zones": {},
    "Tower": {
      "At": {
        "X": 0.14,
        "Y": 0.3
      },
      "Members": [],
      "Excluded": []
    },
    "Desk": [
      {
        "X": 0.28,
        "Y": 0.55,
        "W": 0.67,
        "H": 0.35
      },
      {
        "X": 0.05,
        "Y": 0.15,
        "W": 0.23,
        "H": 0.75
      }
    ],
    "Unplaced": [],
    "Picture": null
  },
  "Devices": {
    "k|1": {
      "Brightness": null,
      "Correction": null,
      "Mode": null,
      "Layers": [
        {
          "Kind": "fade",
          "Color": "#38E9FF",
          "Effect": "wave",
          "Speed": 40,
          "DurationMs": 600,
          "Strength": 100,
          "Mix": "add",
          "Lights": [
            {
              "Index": 1,
              "Name": "W"
            }
          ]
        }
      ]
    }
  }
}
""";
        var r=LightingSettingsCodec.Read(v3);
        Assert.False(r.Newer);Assert.Null(r.Error);
        Assert.Equal(v3.ReplaceLineEndings("\n"),LightingSettingsCodec.Write(r.Settings).ReplaceLineEndings("\n"));
    }
    [Theory]
    [InlineData("idle")]
    [InlineData("lock")]
    [InlineData("noshortcut")]
    [InlineData("shortcutK")]
    [InlineData("idle30")]
    [InlineData("sleep0")]
    [InlineData("sleep5")]
    public void A_changed_everyday_or_a_set_sleep_time_writes_version_4(string change)
    {
        var s=new LightingSettings();
        switch(change)
        {
            case "idle":s.Everyday.IdleOff=true;break;
            case "lock":s.Everyday.LockOff=true;break;
            case "noshortcut":s.Everyday.Shortcut=null;break;
            case "shortcutK":s.Everyday.Shortcut=new(Shortcuts.Ctrl|Shortcuts.Alt,0x4B);break;
            case "idle30":s.Everyday.IdleMinutes=30;break;
            case "sleep0":s.Mouse.SleepMinutes=0;break;
            case "sleep5":s.Mouse.SleepMinutes=5;break;
        }
        var json=LightingSettingsCodec.Write(s);
        Assert.Contains("\"Version\": 4,",json);
        var back=LightingSettingsCodec.Read(json);
        Assert.False(back.Newer);Assert.Null(back.Error);
        Assert.Equal(s.Everyday.IdleOff,back.Settings.Everyday.IdleOff);Assert.Equal(s.Everyday.LockOff,back.Settings.Everyday.LockOff);
        Assert.Equal(s.Everyday.IdleMinutes,back.Settings.Everyday.IdleMinutes);Assert.Equal(s.Everyday.Shortcut,back.Settings.Everyday.Shortcut);
        Assert.Equal(s.Mouse.SleepMinutes,back.Settings.Mouse.SleepMinutes);
    }
    [Fact]
    public void No_shortcut_survives_a_round_trip()
    {
        var s=new LightingSettings();s.Everyday.Shortcut=null;
        var json=LightingSettingsCodec.Write(s);
        Assert.Contains("\"Shortcut\": null",json);
        Assert.Null(LightingSettingsCodec.Read(json).Settings.Everyday.Shortcut);
    }
    [Fact]
    public void A_version_7_file_is_newer_and_not_quarantined()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"Devices":{"k":{"Keys":{"3":{"Name":"W","Color":"#112233"}}}},"Everyday":{"IdleOff":true},"Mouse":{"SleepMinutes":5}}""");
        Assert.True(r.Newer);Assert.False(r.Quarantine);Assert.Null(r.Error);
        Assert.True(r.Settings.Everyday.IdleOff);Assert.Equal(5,r.Settings.Mouse.SleepMinutes);
    }
    [Fact]
    public void A_newer_file_with_a_misshapen_everyday_is_still_read()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"Everyday":7,"Mouse":"x"}""");
        Assert.True(r.Newer);Assert.False(r.Quarantine);Assert.Null(r.Error);
        Assert.Equal(40,r.Settings.Brightness);Assert.True(Everydays.IsDefault(r.Settings.Everyday));Assert.Null(r.Settings.Mouse.SleepMinutes);
    }
    [Fact]
    public void A_newer_file_with_values_this_build_refuses_in_everyday_or_mouse_keeps_the_rest()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"Everyday":{"IdleMinutes":3},"Mouse":{"SleepMinutes":4}}""");
        Assert.True(r.Newer);Assert.False(r.Quarantine);Assert.Null(r.Error);
        Assert.Equal(40,r.Settings.Brightness);Assert.True(Everydays.IsDefault(r.Settings.Everyday));Assert.Null(r.Settings.Mouse.SleepMinutes);
    }
    [Fact]
    public void A_current_file_with_a_bad_everyday_or_sleep_time_is_quarantined()
    {
        Assert.True(LightingSettingsCodec.Read("""{"Version":4,"Everyday":{"IdleMinutes":3}}""").Quarantine);
        Assert.True(LightingSettingsCodec.Read("""{"Version":4,"Mouse":{"SleepMinutes":4}}""").Quarantine);
        Assert.Throws<InvalidDataException>(()=>LightingSettingsCodec.Write(new LightingSettings{Mouse=new MouseSettings{SleepMinutes=4}}));
    }
    [Fact]
    public void A_newer_file_with_a_bad_idle_time_keeps_its_device_table()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"Devices":{"k":{"Brightness":70}},"Everyday":{"IdleMinutes":3}}""");
        Assert.True(r.Newer);Assert.Null(r.Error);
        Assert.Equal(70,r.Settings.Devices["k"].Brightness);Assert.True(Everydays.IsDefault(r.Settings.Everyday));
    }
    // Order of resets is Everyday and Mouse, then Devices, then Effect and Layout: a bad device table costs the (valid) Everyday and Mouse too,
    // since they were reset first; the brightness and the Effect still count.
    [Fact]
    public void A_newer_file_with_a_bad_device_table_loses_Everyday_and_Mouse_but_keeps_the_rest()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"Devices":{"k":{"Mode":{"Kind":"fire"}}},"Everyday":{"IdleOff":true},"Mouse":{"SleepMinutes":5}}""");
        Assert.True(r.Newer);Assert.Null(r.Error);
        Assert.Equal(40,r.Settings.Brightness);Assert.Empty(r.Settings.Devices);
        Assert.True(Everydays.IsDefault(r.Settings.Everyday));Assert.Null(r.Settings.Mouse.SleepMinutes);
    }
    [Fact]
    public void WithLightsOff_shares_tables_and_leaves_the_original_on()
    {
        var s=new LightingSettings{Brightness=40};s.Everyday.IdleOff=true;
        var off=s.WithLightsOff();
        Assert.False(off.LightsOn);Assert.True(s.LightsOn);
        Assert.Same(s.ZoneColors,off.ZoneColors);Assert.Same(s.HardwareModes,off.HardwareModes);Assert.Same(s.Effect,off.Effect);
        Assert.Same(s.Layout,off.Layout);Assert.Same(s.Devices,off.Devices);Assert.Same(s.Everyday,off.Everyday);Assert.Same(s.Mouse,off.Mouse);
        Assert.Equal(40,off.Brightness);
    }
    // Lighting step 5: Hub is written only while it differs from its default, and then as version 5.
    static LightingSettings WithHub(string mode,params (int c,int t,int m)[] parts)=>new(){Brightness=40,Hub=new(){Mode=mode,Parts=parts.Length==0?null:parts.Select(p=>new HubSavedPart{Channel=p.c,Type=p.t,Model=p.m}).ToList()}};
    static readonly (int,int,int)[] OwnersFour={(1,15,0),(2,15,0),(3,15,0),(13,17,2)};
    [Fact]
    public void A_default_hub_is_not_written()
    {
        var json=LightingSettingsCodec.Write(new LightingSettings{Brightness=40});
        Assert.DoesNotContain("\"Hub\"",json);Assert.Contains("\"Version\": 1,",json);
    }
    [Fact]
    public void A_0_22_file_is_written_exactly_as_before()
    {
        const string v4="""
{
  "Version": 4,
  "LightsOn": false,
  "Brightness": 40,
  "DefaultColor": "#112233",
  "ZoneColors": {},
  "HardwareModes": {},
  "Effect": {
    "Kind": "Static",
    "Wave": {
      "Speed": 40,
      "AngleDeg": 0,
      "Spread": 50,
      "Colors": []
    },
    "Breathing": {
      "Speed": 40,
      "AngleDeg": 0,
      "Spread": 50,
      "Colors": []
    },
    "Spectrum": {
      "Speed": 40,
      "AngleDeg": 0,
      "Spread": 50,
      "Colors": []
    }
  },
  "Layout": {
    "Version": 1,
    "Zones": {},
    "Tower": {
      "At": {
        "X": 0.14,
        "Y": 0.3
      },
      "Members": [],
      "Excluded": []
    },
    "Desk": [
      {
        "X": 0.28,
        "Y": 0.55,
        "W": 0.67,
        "H": 0.35
      },
      {
        "X": 0.05,
        "Y": 0.15,
        "W": 0.23,
        "H": 0.75
      }
    ],
    "Unplaced": [],
    "Picture": null
  },
  "Devices": {
    "k|1": {
      "Brightness": null,
      "Correction": null,
      "Mode": null,
      "Layers": [
        {
          "Kind": "fade",
          "Color": "#38E9FF",
          "Effect": "wave",
          "Speed": 40,
          "DurationMs": 600,
          "Strength": 100,
          "Mix": "add",
          "Lights": [
            {
              "Index": 1,
              "Name": "W"
            }
          ]
        }
      ]
    }
  },
  "Everyday": {
    "Shortcut": {
      "Modifiers": 3,
      "Key": 76
    },
    "IdleOff": true,
    "IdleMinutes": 10,
    "LockOff": false
  },
  "Mouse": {
    "SleepMinutes": 5
  }
}
""";
        var r=LightingSettingsCodec.Read(v4);
        Assert.False(r.Newer);Assert.Null(r.Error);Assert.True(Hubs.IsDefault(r.Settings.Hub));
        Assert.Equal(v4.ReplaceLineEndings("\n"),LightingSettingsCodec.Write(r.Settings).ReplaceLineEndings("\n"));
    }
    [Fact]
    public void A_0_23_file_is_written_exactly_as_before()
    {
        const string v5="""
{
  "Version": 5,
  "LightsOn": false,
  "Brightness": 40,
  "DefaultColor": "#112233",
  "ZoneColors": {},
  "HardwareModes": {},
  "Effect": {
    "Kind": "Static",
    "Wave": {
      "Speed": 40,
      "AngleDeg": 0,
      "Spread": 50,
      "Colors": []
    },
    "Breathing": {
      "Speed": 40,
      "AngleDeg": 0,
      "Spread": 50,
      "Colors": []
    },
    "Spectrum": {
      "Speed": 40,
      "AngleDeg": 0,
      "Spread": 50,
      "Colors": []
    }
  },
  "Layout": {
    "Version": 1,
    "Zones": {},
    "Tower": {
      "At": {
        "X": 0.14,
        "Y": 0.3
      },
      "Members": [],
      "Excluded": []
    },
    "Desk": [
      {
        "X": 0.28,
        "Y": 0.55,
        "W": 0.67,
        "H": 0.35
      },
      {
        "X": 0.05,
        "Y": 0.15,
        "W": 0.23,
        "H": 0.75
      }
    ],
    "Unplaced": [],
    "Picture": null
  },
  "Devices": {
    "k|1": {
      "Brightness": null,
      "Correction": null,
      "Mode": null,
      "Layers": [
        {
          "Kind": "fade",
          "Color": "#38E9FF",
          "Effect": "wave",
          "Speed": 40,
          "DurationMs": 600,
          "Strength": 100,
          "Mix": "add",
          "Lights": [
            {
              "Index": 1,
              "Name": "W"
            }
          ]
        }
      ]
    }
  },
  "Everyday": {
    "Shortcut": {
      "Modifiers": 3,
      "Key": 76
    },
    "IdleOff": true,
    "IdleMinutes": 10,
    "LockOff": false
  },
  "Mouse": {
    "SleepMinutes": 5
  },
  "Hub": {
    "Mode": "driven",
    "Stop": null,
    "Parts": [
      {
        "Channel": 1,
        "Type": 15,
        "Model": 0
      },
      {
        "Channel": 2,
        "Type": 15,
        "Model": 0
      },
      {
        "Channel": 3,
        "Type": 15,
        "Model": 0
      },
      {
        "Channel": 13,
        "Type": 17,
        "Model": 2
      }
    ]
  }
}
""";
        var r=LightingSettingsCodec.Read(v5);
        Assert.False(r.Newer);Assert.Null(r.Error);Assert.Equal("driven",r.Settings.Hub.Mode);Assert.True(DeadWare.Core.Fans.IsDefault(r.Settings.Fans));
        Assert.Equal(v5.ReplaceLineEndings("\n"),LightingSettingsCodec.Write(r.Settings).ReplaceLineEndings("\n"));
    }
    [Fact]
    public void Driven_writes_version_5_and_the_mode_as_text()
    {
        var json=LightingSettingsCodec.Write(WithHub("driven"));
        Assert.Contains("\"Version\": 5,",json);Assert.Contains("\"Mode\": \"driven\"",json);
        Assert.Equal("driven",LightingSettingsCodec.Read(json).Settings.Hub.Mode);
    }
    [Fact]
    public void Stopped_round_trips_with_its_numbers()
    {
        var s=new LightingSettings{Hub=new(){Mode="stopped",Stop=new(){Kind="slower",Part="pump",Number=1,Before=2716,After=2010}}};
        var back=LightingSettingsCodec.Read(LightingSettingsCodec.Write(s));
        Assert.False(back.Newer);Assert.Null(back.Error);
        var h=back.Settings.Hub;
        Assert.Equal("stopped",h.Mode);Assert.Equal("slower",h.Stop!.Kind);Assert.Equal("pump",h.Stop.Part);Assert.Equal(1,h.Stop.Number);
        Assert.Equal(2716,h.Stop.Before);Assert.Equal(2010,h.Stop.After);
    }
    [Fact]
    public void Parts_are_written_only_outside_openrgb()
    {
        var json=LightingSettingsCodec.Write(WithHub("driven",OwnersFour));
        Assert.Contains("\"Channel\": 13,",json);Assert.Contains("\"Type\": 17,",json);Assert.Contains("\"Model\": 2",json);
        var parts=LightingSettingsCodec.Read(json).Settings.Hub.Parts!;
        Assert.Equal(new[]{(1,15,0),(2,15,0),(3,15,0),(13,17,2)},parts.Select(p=>(p.Channel,p.Type,p.Model)).ToArray());
        Assert.DoesNotContain("\"Hub\"",LightingSettingsCodec.Write(WithHub("openrgb")));
    }
    [Fact]
    public void Back_to_openrgb_drops_the_parts()
    {
        var s=WithHub("driven",OwnersFour);
        s.Hub=new();
        var json=LightingSettingsCodec.Write(s);
        Assert.DoesNotContain("\"Hub\"",json);Assert.DoesNotContain("\"Parts\"",json);Assert.Contains("\"Version\": 1,",json);
    }
    [Fact]
    public void A_current_file_with_parts_in_mode_openrgb_is_quarantined()
    {
        var r=LightingSettingsCodec.Read("""{"Version":5,"Hub":{"Mode":"openrgb","Parts":[{"Channel":1,"Type":15,"Model":0}]}}""");
        Assert.True(r.Quarantine);Assert.NotNull(r.Error);Assert.False(r.Newer);
    }
    [Fact]
    public void Back_to_openrgb_writes_the_earlier_version()
    {
        var s=WithHub("driven");
        Assert.Contains("\"Version\": 5,",LightingSettingsCodec.Write(s));
        s.Hub=new();
        Assert.Contains("\"Version\": 1,",LightingSettingsCodec.Write(s));
        s.Hub=new();s.Everyday.IdleOff=true;
        Assert.Contains("\"Version\": 4,",LightingSettingsCodec.Write(s));
    }
    [Fact]
    public void A_newer_file_with_a_misshapen_hub_is_still_read()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"Hub":[1,2]}""");
        Assert.True(r.Newer);Assert.Null(r.Error);Assert.False(r.Quarantine);
        Assert.Equal(40,r.Settings.Brightness);Assert.Equal("openrgb",r.Settings.Hub.Mode);
    }
    [Fact]
    public void A_newer_file_with_a_hub_mode_this_build_refuses_keeps_its_device_table()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"Devices":{"k":{"Brightness":70}},"Hub":{"Mode":"leaveAlone"}}""");
        Assert.True(r.Newer);Assert.Null(r.Error);
        Assert.Equal(70,r.Settings.Devices["k"].Brightness);Assert.Equal("openrgb",r.Settings.Hub.Mode);
    }
    [Fact]
    public void A_current_file_with_an_unknown_hub_mode_is_quarantined()
    {
        var r=LightingSettingsCodec.Read("""{"Version":5,"Hub":{"Mode":"leaveAlone"}}""");
        Assert.True(r.Quarantine);Assert.NotNull(r.Error);
    }
    // Lighting step 6: Fans is written only while it differs from its default, and the version is 6 only while the fans' mode is not openrgb.
    [Fact]
    public void A_default_fans_member_is_not_written()
    {
        var json=LightingSettingsCodec.Write(new LightingSettings{Brightness=40});
        Assert.DoesNotContain("\"Fans\"",json);Assert.Contains("\"Version\": 1,",json);
    }
    [Fact]
    public void Empty_inner_settings_count_as_default()
    {
        var s=new LightingSettings{Brightness=40};
        s.Fans.Settings["gears"]=new();
        Assert.DoesNotContain("\"Fans\"",LightingSettingsCodec.Write(s));
    }
    [Fact]
    public void Driven_writes_version_6_and_the_mode_as_text()
    {
        var s=new LightingSettings{Brightness=40};s.Fans.Mode="driven";
        var json=LightingSettingsCodec.Write(s);
        Assert.Contains("\"Version\": 6,",json);Assert.Contains("\"Fans\": {",json);Assert.Contains("\"Mode\": \"driven\"",json);
        var back=LightingSettingsCodec.Read(json);
        Assert.False(back.Newer);Assert.Null(back.Error);Assert.Equal("driven",back.Settings.Fans.Mode);
    }
    [Fact]
    public void Choices_with_the_switch_off_are_written_at_the_earlier_version()
    {
        var s=new LightingSettings{Brightness=40};s.Fans.Effect="gears";
        var json=LightingSettingsCodec.Write(s);
        Assert.Contains("\"Fans\": {",json);Assert.Contains("\"Effect\": \"gears\"",json);Assert.Contains("\"Version\": 1,",json);
        s.Hub.Mode="driven";
        Assert.Contains("\"Version\": 5,",LightingSettingsCodec.Write(s));
    }
    [Fact]
    public void Back_to_openrgb_writes_the_earlier_version_for_the_fans()
    {
        var s=new LightingSettings{Brightness=40};s.Fans.Mode="driven";
        Assert.Contains("\"Version\": 6,",LightingSettingsCodec.Write(s));
        s.Fans.Mode="openrgb";
        Assert.Contains("\"Version\": 1,",LightingSettingsCodec.Write(s));
        s.Fans=new();
        Assert.DoesNotContain("\"Fans\"",LightingSettingsCodec.Write(s));
    }
    [Fact]
    public void A_newer_file_with_a_misshapen_fans_member_is_still_read()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"Fans":[1,2]}""");
        Assert.True(r.Newer);Assert.Null(r.Error);Assert.False(r.Quarantine);
        Assert.Equal(40,r.Settings.Brightness);Assert.Equal("openrgb",r.Settings.Fans.Mode);
    }
    [Fact]
    public void A_newer_file_whose_fans_this_build_refuses_keeps_its_device_table()
    {
        var r=LightingSettingsCodec.Read("""{"Version":7,"Brightness":40,"Devices":{"k":{"Brightness":70}},"Fans":{"Mode":"leaveAlone"}}""");
        Assert.True(r.Newer);Assert.Null(r.Error);
        Assert.Equal(70,r.Settings.Devices["k"].Brightness);Assert.Equal("openrgb",r.Settings.Fans.Mode);
    }
    [Fact]
    public void A_current_file_with_an_unknown_fans_mode_is_quarantined()
    {
        var r=LightingSettingsCodec.Read("""{"Version":6,"Fans":{"Mode":"leaveAlone"}}""");
        Assert.True(r.Quarantine);Assert.NotNull(r.Error);
    }
    [Theory]
    [InlineData("""{"Version":6,"Fans":{"Settings":null}}""")]
    [InlineData("""{"Version":6,"Fans":{"OwnColors":null}}""")]
    public void A_current_file_with_null_fans_members_is_quarantined(string json)
    {
        var r=LightingSettingsCodec.Read(json);
        Assert.True(r.Quarantine);Assert.NotNull(r.Error);Assert.False(r.Newer);
    }
    [Theory]
    [InlineData("""{"Version":7,"Fans":{"Settings":null}}""")]
    [InlineData("""{"Version":7,"Fans":{"OwnColors":null}}""")]
    public void A_newer_file_with_null_fans_members_is_read_with_the_fans_reset(string json)
    {
        var r=LightingSettingsCodec.Read(json);
        Assert.True(r.Newer);Assert.Null(r.Error);Assert.False(r.Quarantine);
        Assert.Equal("openrgb",r.Settings.Fans.Mode);Assert.Empty(r.Settings.Fans.Settings);Assert.Equal(3,r.Settings.Fans.OwnColors.Count);
    }
}

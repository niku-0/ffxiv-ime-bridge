using FfxivImeBridge.Capture;
using Xunit;

namespace FfxivImeBridge.Tests;

public sealed class FocusSnapshotTests
{
    [Fact]
    public void The_chat_box_is_focused_when_the_active_text_input_belongs_to_chat_log()
    {
        Assert.True(new FocusSnapshot(TextInputActive: true, OwnerAddon: "ChatLog", UiHidden: false, WindowActive: true).ChatBoxFocused);
    }

    [Fact]
    public void The_chat_box_is_not_focused_while_the_game_window_is_inactive()
    {
        Assert.False(new FocusSnapshot(TextInputActive: true, OwnerAddon: "ChatLog", UiHidden: false, WindowActive: false).ChatBoxFocused);
    }

    [Fact]
    public void Another_addons_text_input_is_not_the_chat_box()
    {
        Assert.False(new FocusSnapshot(TextInputActive: true, OwnerAddon: "LookingForGroupCondition", UiHidden: false, WindowActive: true).ChatBoxFocused);
    }

    [Fact]
    public void An_unresolved_owner_is_not_the_chat_box()
    {
        Assert.False(new FocusSnapshot(TextInputActive: true, OwnerAddon: null, UiHidden: false, WindowActive: true).ChatBoxFocused);
    }

    [Fact]
    public void Nothing_is_focused_without_an_active_text_input_or_with_the_ui_hidden()
    {
        Assert.False(new FocusSnapshot(TextInputActive: false, OwnerAddon: "ChatLog", UiHidden: false, WindowActive: true).ChatBoxFocused);
        Assert.False(new FocusSnapshot(TextInputActive: true, OwnerAddon: "ChatLog", UiHidden: true, WindowActive: true).ChatBoxFocused);
    }

    private static FocusSnapshot In(string addon, bool ime, bool multiLine = false) =>
        new(
            TextInputActive: true,
            OwnerAddon: addon,
            UiHidden: false,
            WindowActive: true,
            OwnerInstance: 4,
            OwnerNodePath: "29",
            ImeEnabled: ime,
            MultiLine: multiLine
        );

    [Fact]
    public void A_one_line_field_with_the_game_ime_flag_on_is_a_text_field_and_carries_its_window_instance_and_node()
    {
        var snapshot = In("ItemSearch", ime: true);

        Assert.Equal(new TextFieldId("ItemSearch", 4, "29"), snapshot.Field);
        Assert.False(snapshot.ChatBoxFocused);
    }

    [Fact]
    public void A_field_with_the_game_ime_flag_off_is_not_a_text_field()
    {
        Assert.Null(In("InputString", ime: false).Field);
    }

    [Fact]
    public void A_multi_line_field_with_the_game_ime_flag_on_is_a_text_field()
    {
        Assert.Equal(new TextFieldId("LetterEditor", 4, "29"), In("LetterEditor", ime: true, multiLine: true).Field);
    }

    [Fact]
    public void A_multi_line_field_with_the_game_ime_flag_off_is_not_a_text_field()
    {
        Assert.Null(In("LetterEditor", ime: false, multiLine: true).Field);
    }

    [Fact]
    public void The_macro_text_is_node_119_of_the_macro_window_and_the_macro_name_is_not()
    {
        Assert.True(Fields.MacroText.IsMacroText);
        Assert.True(new TextFieldId("Macro", 9, "7/119").IsMacroText);
        Assert.False(Fields.MacroName.IsMacroText);
        Assert.False(new TextFieldId("Macro", 9, "7/1119").IsMacroText);
        Assert.False(new TextFieldId("LetterEditor", 9, "119").IsMacroText);
    }

    [Fact]
    public void Keybound_Brawler_is_never_a_text_field_even_with_the_ime_flag_on()
    {
        Assert.Null(In("KTGInput", ime: true).Field);
    }

    [Fact]
    public void The_chat_box_is_a_text_field_whatever_its_flags_read()
    {
        Assert.True(In("ChatLog", ime: false, multiLine: true).ChatBoxFocused);
    }

    [Fact]
    public void A_text_field_is_lost_with_the_window_inactive_the_ui_hidden_or_no_active_input()
    {
        Assert.Null((In("ItemSearch", ime: true) with { WindowActive = false }).Field);
        Assert.Null((In("ItemSearch", ime: true) with { UiHidden = true }).Field);
        Assert.Null((In("ItemSearch", ime: true) with { TextInputActive = false }).Field);
    }

    [Fact]
    public void Two_fields_in_one_window_and_one_field_in_two_windows_are_different_identities()
    {
        Assert.NotEqual(In("Macro", ime: true).Field, (In("Macro", ime: true) with { OwnerNodePath = "30" }).Field);
        Assert.NotEqual(In("Macro", ime: true).Field, (In("Macro", ime: true) with { OwnerInstance = 5 }).Field);
    }

    [Fact]
    public void Five_answer_fields_with_the_same_node_id_in_different_enclosing_components_are_five_identities()
    {
        var answers = new[] { "24/4", "25/4", "26/4", "27/4", "28/4" }
            .Select(path => (In("CircleQuestionnaire", ime: true) with { OwnerNodePath = path }).Field)
            .ToArray();

        Assert.Equal(5, answers.Distinct().Count());
    }
}

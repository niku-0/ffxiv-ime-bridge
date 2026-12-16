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

    private static TextFieldGroup? GroupOf(string window, string node, uint maxLine, uint maxByte, bool multiLine) =>
        (In(window, ime: true, multiLine) with { OwnerNodePath = node, MaxLine = maxLine, MaxByte = maxByte }).Group;

    // FFIB-59's plan: the window, node and limits of all 70 fields as read from the game's files, version 2026.11.25.
    // Where no window name was found, the layout file's name stands in for it.
    [Theory]
    [InlineData("SupportDesk", "31", 0, 0, false)]
    [InlineData("SupportDeskEdit", "10", 0, 0, false)]
    [InlineData("SupportDeskEdit", "12", 0, 0, true)]
    [InlineData("TofuImport", "3", 30, 0, true)]
    [InlineData("AOZNotebookFilterSettings", "5", 1, 0, false)]
    [InlineData("CabinetWithdraw", "8", 1, 0, false)]
    [InlineData("Description", "12", 1, 0, false)]
    [InlineData("DescriptionDD", "13", 1, 0, false)]
    [InlineData("Emote", "45", 1, 0, false)]
    [InlineData("FishGuide2", "123", 1, 0, false)]
    [InlineData("GatheringNote", "4", 1, 0, false)]
    [InlineData("HousingCatalogPreview", "6", 1, 0, false)]
    [InlineData("HousingGoods", "15", 1, 0, false)]
    [InlineData("HowToList", "3", 1, 0, false)]
    [InlineData("ItemSearch", "5", 1, 0, false)]
    [InlineData("Journal", "7", 1, 0, false)]
    [InlineData("MinionNoteBook", "21", 1, 0, false)]
    [InlineData("MiragePrismPrismBox", "15", 1, 0, false)]
    [InlineData("MiragePrismPrismBoxFilter", "18", 1, 0, false)]
    [InlineData("MJIHousingGoods", "16", 1, 0, false)]
    [InlineData("MJIMinionNoteBook", "22", 1, 0, false)]
    [InlineData("MountNoteBook", "21", 1, 0, false)]
    [InlineData("Orchestrion", "25", 1, 0, false)]
    [InlineData("OrchestrionPlayListSelect", "25", 1, 0, false)]
    [InlineData("OrnamentNoteBook", "21", 1, 0, false)]
    [InlineData("RecipeNote", "26", 1, 0, false)]
    [InlineData("RetainerTaskSupply", "8", 1, 0, false)]
    [InlineData("XBMMonsterNotebookFilterSetting", "5", 1, 0, false)]
    public void Searches_the_support_desk_and_share_codes_are_game_fields(string window, string node, uint maxLine, uint maxByte, bool multiLine)
    {
        Assert.Equal(TextFieldGroup.Game, GroupOf(window, node, maxLine, maxByte, multiLine));
    }

    [Theory]
    [InlineData("?134b819b", "3", 2, 192, true)]
    [InlineData("AlarmSettings", "32", 0, 0, false)]
    [InlineData("AOZActiveSetInputString", "6", 0, 0, false)]
    [InlineData("BeginnerChatKick", "4", 4, 300, true)]
    [InlineData("BlackListInputMemo", "5", 1, 96, false)]
    [InlineData("charamake_datainputstring", "4", 4, 120, true)]
    [InlineData("CircleBookWriteMessage", "3", 2, 96, true)]
    [InlineData("CircleFinderHighlight", "12", 1, 36, false)]
    [InlineData("CircleFinderHighlight", "7", 1, 36, false)]
    [InlineData("CircleFinderSetting", "27", 2, 192, true)]
    [InlineData("CircleNameInputString", "7", 1, 60, false)]
    [InlineData("CircleBookQuestion", "10", 1, 96, false)]
    [InlineData("CircleBookQuestion", "24/4", 1, 36, false)]
    [InlineData("CircleBookQuestion", "25/4", 1, 36, false)]
    [InlineData("CircleBookQuestion", "26/4", 1, 36, false)]
    [InlineData("CircleBookQuestion", "27/4", 1, 36, false)]
    [InlineData("CircleBookQuestion", "28/4", 1, 36, false)]
    [InlineData("LogFilterInputString", "4", 0, 0, false)]
    [InlineData("LogFilterInputString", "7", 0, 0, true)]
    [InlineData("FreeCompanyInputMessage", "3", 2, 192, true)]
    [InlineData("FreeCompanyInputString", "2", 1, 96, false)]
    [InlineData("FreeCompanyInputString", "3", 2, 192, true)]
    [InlineData("FreeCompanyProfileEdit", "4", 2, 192, true)]
    [InlineData("HousingEditMessage", "2", 2, 192, true)]
    [InlineData("InputMessage", "2", 1, 96, false)]
    [InlineData("InputMessage", "3", 2, 192, true)]
    [InlineData("InputSearchComment", "2", 4, 192, true)]
    [InlineData("InputString", "12", 0, 0, false)]
    [InlineData("InputString", "14", 0, 0, false)]
    [InlineData("InputString", "17", 0, 0, false)]
    [InlineData("InputString", "9", 0, 0, false)]
    [InlineData("LetterEditor", "5", 10, 600, true)]
    [InlineData("LookingForGroupCondition", "22", 2, 192, true)]
    [InlineData("LookingForGroupSearch", "53", 0, 0, false)]
    [InlineData("LookingForGroupSearch", "54", 0, 0, false)]
    [InlineData("Macro", "118", 0, 60, false)]
    [InlineData("Macro", "119", 15, 180, true)]
    [InlineData("MJIAnimalNameInput", "7", 1, 60, false)]
    [InlineData("NgWordEdit", "4", 1, 500, false)]
    [InlineData("SocialDetailA", "92", 4, 192, true)]
    [InlineData("TofuSaveDialog", "11", 1, 96, false)]
    [InlineData("TofuSaveDialog", "8", 1, 96, false)]
    public void Every_other_field_the_game_has_is_a_player_field(string window, string node, uint maxLine, uint maxByte, bool multiLine)
    {
        Assert.Equal(TextFieldGroup.Player, GroupOf(window, node, maxLine, maxByte, multiLine));
    }

    // FFIB-59's plan: a field a later patch adds sorts by its limits alone.
    [Theory]
    [InlineData(1, 0, false, "Game")]
    [InlineData(1, 96, false, "Player")]
    [InlineData(0, 0, false, "Player")]
    [InlineData(2, 0, false, "Player")]
    [InlineData(1, 0, true, "Player")]
    public void An_unlisted_field_is_a_game_field_only_with_one_line_and_no_byte_limit(uint maxLine, uint maxByte, bool multiLine, string group)
    {
        Assert.Equal(group, GroupOf("AddedByALaterPatch", "3", maxLine, maxByte, multiLine).ToString());
    }

    [Fact]
    public void The_chat_box_is_in_neither_group_and_a_field_that_does_not_count_has_none()
    {
        Assert.Equal(TextFieldGroup.ChatBox, GroupOf("ChatLog", "7", maxLine: 1, maxByte: 0, multiLine: false));
        Assert.Null((In("ItemSearch", ime: false) with { MaxLine = 1 }).Group);
    }
}

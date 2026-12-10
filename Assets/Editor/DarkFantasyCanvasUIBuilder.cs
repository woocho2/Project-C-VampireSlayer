using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 프리팹 없이 FieldScene/BattleScene의 Canvas(또는 Field HUD) 하위에 직접
/// 다크 판타지 UI 계층을 생성·배선하는 순수 Canvas 빌더.
/// </summary>
internal static class DarkFantasyCanvasUIBuilder
{
    private readonly struct EquipmentChromeRefs
    {
        public readonly GameObject Root;
        public readonly RectTransform LeftPane;
        public readonly RectTransform RightPane;
        public readonly Button SwitchModeButton;
        public readonly Button CloseButton;
        public readonly Button DavidTabBtn;
        public readonly TMP_Text DavidTabLabel;
        public readonly Image DavidTabUnderline;
        public readonly Button TeresTabBtn;
        public readonly TMP_Text TeresTabLabel;
        public readonly Image TeresTabUnderline;
        public readonly TMP_Text StatsText;

        public EquipmentChromeRefs(
            GameObject root, RectTransform leftPane, RectTransform rightPane,
            Button switchModeButton, Button closeButton,
            Button davidTabBtn, TMP_Text davidTabLabel, Image davidTabUnderline,
            Button teresTabBtn, TMP_Text teresTabLabel, Image teresTabUnderline,
            TMP_Text statsText)
        {
            Root = root;
            LeftPane = leftPane;
            RightPane = rightPane;
            SwitchModeButton = switchModeButton;
            CloseButton = closeButton;
            DavidTabBtn = davidTabBtn;
            DavidTabLabel = davidTabLabel;
            DavidTabUnderline = davidTabUnderline;
            TeresTabBtn = teresTabBtn;
            TeresTabLabel = teresTabLabel;
            TeresTabUnderline = teresTabUnderline;
            StatsText = statsText;
        }
    }

    // =========================================================================
    // 1. Rune Equipment Window (Field HUD 하위 Canvas 직속 배치)
    // =========================================================================
    internal static FieldRuneLoadoutUI BuildRuneEquipmentWindowInCanvas(Transform parent, DarkFantasySceneUISync.ThemeSprites theme)
    {
        EquipmentChromeRefs c = BuildEquipmentWindowChrome(
            parent, "Rune Equipment Window", "RUNE EQUIPMENT", "ARCANE RUNES", runesActive: true, theme);

        // Left: Scroll View + Row Template + Empty Notice
        RectTransform scroll = Node("Scroll View", c.LeftPane, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, -21f, -36f, -70f);
        AddImage(scroll, null, Image.Type.Simple, new Color(1f, 1f, 1f, 0.01f), raycast: true);
        var mask = scroll.gameObject.AddComponent<Mask>();
        mask.showMaskGraphic = false;

        RectTransform content = Node("Content", scroll, true, 0f, 1f, 1f, 1f, 0.5f, 1f, 0f, 0f, 0f, 0f);
        AddVLayout(content, 12f, 2);
        var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scrollRect = scroll.gameObject.AddComponent<ScrollRect>();
        scrollRect.content = content;
        scrollRect.viewport = scroll;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 25f;

        RectTransform rowTpl = Node("Rune Row Template", content, false, 0f, 1f, 1f, 1f, 0.5f, 1f, 0f, 0f, 0f, 104f);
        AddLayoutEl(rowTpl, 104f);
        Image rowFill = AddImage(rowTpl, theme.Fill, Image.Type.Sliced, new Color(0.055f, 0.062f, 0.088f, 0.88f), raycast: true);
        AddButton(rowTpl, rowFill, Selectable.Transition.ColorTint);
        RectTransform rowBorder = Node("Frame", rowTpl, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(rowBorder, theme.Border, Image.Type.Sliced, new Color(0.56f, 0.60f, 0.68f, 0.40f), raycast: false);
        RectTransform rowIcon = Node("Icon", rowTpl, true, 0f, 0.5f, 0f, 0.5f, 0f, 0.5f, 14f, 0f, 74f, 74f);
        AddImage(rowIcon, theme.RuneCounter, Image.Type.Simple, Color.white, raycast: false, preserveAspect: true);
        RectTransform rowName = Node("Name", rowTpl, true, 0f, 1f, 1f, 1f, 0f, 1f, 102f, -12f, -210f, 32f);
        AddTMP(rowName, "반격의 룬", theme.FontDotum, 18.5f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Left, 0f, false);
        RectTransform rowStat = Node("Status", rowTpl, true, 1f, 1f, 1f, 1f, 1f, 1f, -16f, -12f, 92f, 32f);
        AddTMP(rowStat, "READY", theme.FontDotum, 12f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 1f), TextAlignmentOptions.Right, 1.5f, false);
        RectTransform rowEff = Node("Effect", rowTpl, true, 0f, 0f, 1f, 1f, 0f, 1f, 102f, -46f, -118f, -58f);
        AddTMP(rowEff, "효과 설명", theme.FontDotum, 13.5f, FontStyles.Normal, new Color(0.72f, 0.74f, 0.80f, 0.92f), TextAlignmentOptions.TopLeft, 0f, true);

        RectTransform emptyNotice = Node("Empty Notice", c.LeftPane, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, -21f, -36f, -70f);
        AddTMP(emptyNotice, "획득한 룬이 없습니다", theme.FontDotum, 15f, FontStyles.Normal, new Color(0.72f, 0.74f, 0.80f, 0.88f), TextAlignmentOptions.Center, 0f, true);

        // Right: Rune Sockets Header + Prompt + 2x2 Sockets + Footer
        RectTransform rTitle = Node("Title", c.RightPane, true, 0f, 1f, 1f, 1f, 0f, 1f, 18f, -14f, -36f, 36f);
        AddTMP(rTitle, "RUNE SOCKETS", theme.FontBatang, 14f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 0.95f), TextAlignmentOptions.Left, 3f, false);
        RectTransform prompt = Node("Prompt", c.RightPane, true, 0f, 1f, 1f, 1f, 0f, 1f, 18f, -48f, -36f, 24f);
        TMP_Text promptTmp = AddTMP(prompt, "왼쪽 목록에서 룬을 선택한 뒤 오른쪽 소켓에 각인하세요", theme.FontDotum, 12.5f, FontStyles.Normal, new Color(0.72f, 0.74f, 0.80f, 0.90f), TextAlignmentOptions.Left, 0f, false);

        RectTransform slotsGroup = Node("Slots", c.RightPane, true, 0.04f, 0.10f, 0.96f, 0.865f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        (float ax0, float ay0, float ax1, float ay1, string title, Sprite spr)[] slotDefs =
        {
            (0.00f, 0.51f, 0.48f, 1.00f, "I · LV.1",    theme.RuneEmpty),
            (0.52f, 0.51f, 1.00f, 1.00f, "II · LV.5",   theme.RuneLocked),
            (0.00f, 0.00f, 0.48f, 0.49f, "III · LV.10", theme.RuneLocked),
            (0.52f, 0.00f, 1.00f, 0.49f, "IV · LV.20",  theme.RuneLocked),
        };

        var slotBtns = new Button[4];
        var slotAuras = new Image[4];
        var slotIcons = new Image[4];
        var slotTitles = new TMP_Text[4];
        var slotNames = new TMP_Text[4];
        var slotEffs = new TMP_Text[4];

        for (int i = 0; i < 4; i++)
        {
            var d = slotDefs[i];
            RectTransform sn = Node($"Slot {i + 1}", slotsGroup, true, d.ax0, d.ay0, d.ax1, d.ay1, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            Image sHit = AddImage(sn, null, Image.Type.Simple, new Color(0f, 0f, 0f, 0.001f), raycast: true);
            slotBtns[i] = AddButton(sn, sHit, Selectable.Transition.None);

            RectTransform sTitle = Node("Title", sn, true, 0f, 1f, 1f, 1f, 0.5f, 1f, 0f, -6f, -16f, 24f);
            slotTitles[i] = AddTMP(sTitle, d.title, theme.FontDotum, 13.5f, FontStyles.Bold, new Color(0.72f, 0.74f, 0.80f, 0.95f), TextAlignmentOptions.Center, 2.5f, false);

            RectTransform sAura = Node("Aura", sn, true, 0.5f, 0.56f, 0.5f, 0.56f, 0.5f, 0.5f, 0f, 0f, 152f, 152f);
            slotAuras[i] = AddImage(sAura, theme.RadialAura, Image.Type.Simple, Color.clear, raycast: false, preserveAspect: true);

            RectTransform sIcon = Node("Icon", sn, true, 0.5f, 0.56f, 0.5f, 0.56f, 0.5f, 0.5f, 0f, 0f, 110f, 110f);
            slotIcons[i] = AddImage(sIcon, d.spr, Image.Type.Simple, Color.white, raycast: false, preserveAspect: true);

            RectTransform sName = Node("Name", sn, true, 0f, 0f, 1f, 0f, 0.5f, 0f, 0f, 30f, -16f, 22f);
            slotNames[i] = AddTMP(sName, "소켓", theme.FontDotum, 15.5f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Center, 0f, false);

            RectTransform sEff = Node("Effect", sn, true, 0f, 0f, 1f, 0f, 0.5f, 0f, 0f, 6f, -16f, 22f);
            slotEffs[i] = AddTMP(sEff, string.Empty, theme.FontDotum, 11.5f, FontStyles.Normal, new Color(0.72f, 0.74f, 0.80f, 0.90f), TextAlignmentOptions.Center, 0f, false);
        }

        // Footer
        RectTransform footer = Node("Footer", c.RightPane, true, 0f, 0f, 1f, 0f, 0.5f, 0f, 0f, 14f, -36f, 40f);
        RectTransform unlockCnt = Node("Unlock Count", footer, true, 0f, 0f, 0.55f, 1f, 0f, 0.5f, 0f, 0f, 0f, 0f);
        TMP_Text unlockCntTmp = AddTMP(unlockCnt, "UNLOCKED  1 / 4", theme.FontDotum, 12.5f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 0.90f), TextAlignmentOptions.Left, 1.5f, false);

        RectTransform unequip = Node("Unequip Button", footer, true, 1f, 0f, 1f, 1f, 1f, 0.5f, 0f, 0f, 128f, 0f);
        Image unFill = AddImage(unequip, theme.Fill, Image.Type.Sliced, new Color(0.08f, 0.03f, 0.05f, 0.90f), raycast: true);
        Button unBtn = AddButton(unequip, unFill, Selectable.Transition.ColorTint);
        RectTransform unBdr = Node("Frame", unequip, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        Image unBdrImg = AddImage(unBdr, theme.Border, Image.Type.Sliced, new Color(0.76f, 0.24f, 0.28f, 0.88f), raycast: false);
        RectTransform unLbl = Node("Label", unequip, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        TMP_Text unLblTmp = AddTMP(unLbl, "UNEQUIP", theme.FontDotum, 12.5f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Center, 2f, false);

        // Component + SerializedObject 배선
        var ui = c.Root.AddComponent<FieldRuneLoadoutUI>();
        var so = new SerializedObject(ui);
        so.FindProperty("statsSummaryText").objectReferenceValue = c.StatsText;
        so.FindProperty("closeButton").objectReferenceValue = c.CloseButton;
        so.FindProperty("switchToSkillsButton").objectReferenceValue = c.SwitchModeButton;
        BindMemberTabs(so, c);
        so.FindProperty("listContent").objectReferenceValue = content;
        so.FindProperty("rowTemplate").objectReferenceValue = rowTpl.gameObject;
        so.FindProperty("emptyNotice").objectReferenceValue = emptyNotice.gameObject;
        so.FindProperty("promptText").objectReferenceValue = promptTmp;
        so.FindProperty("unlockCountText").objectReferenceValue = unlockCntTmp;
        so.FindProperty("unequipButton").objectReferenceValue = unBtn;
        so.FindProperty("unequipBorder").objectReferenceValue = unBdrImg;
        so.FindProperty("unequipLabel").objectReferenceValue = unLblTmp;

        SerializedProperty slotsProp = so.FindProperty("slots");
        slotsProp.arraySize = 4;
        for (int i = 0; i < 4; i++)
        {
            SerializedProperty el = slotsProp.GetArrayElementAtIndex(i);
            el.FindPropertyRelative("button").objectReferenceValue = slotBtns[i];
            el.FindPropertyRelative("radialAura").objectReferenceValue = slotAuras[i];
            el.FindPropertyRelative("icon").objectReferenceValue = slotIcons[i];
            el.FindPropertyRelative("titleText").objectReferenceValue = slotTitles[i];
            el.FindPropertyRelative("nameText").objectReferenceValue = slotNames[i];
            el.FindPropertyRelative("effectText").objectReferenceValue = slotEffs[i];
        }

        so.FindProperty("counterRuneSprite").objectReferenceValue = theme.RuneCounter;
        so.FindProperty("impactRuneSprite").objectReferenceValue = theme.RuneImpact;
        so.FindProperty("shotRuneSprite").objectReferenceValue = theme.RuneShot;
        so.FindProperty("emptySocketSprite").objectReferenceValue = theme.RuneEmpty;
        so.FindProperty("lockedSocketSprite").objectReferenceValue = theme.RuneLocked;
        so.ApplyModifiedPropertiesWithoutUndo();

        c.Root.SetActive(false);
        Undo.RegisterCreatedObjectUndo(c.Root, "Create Rune Equipment Window in Canvas");
        return ui;
    }

    // =========================================================================
    // 2. Skill Equipment Window (Field HUD 하위 Canvas 직속 배치)
    // =========================================================================
    internal static FieldSkillWindowUI BuildSkillEquipmentWindowInCanvas(Transform parent, DarkFantasySceneUISync.ThemeSprites theme)
    {
        EquipmentChromeRefs c = BuildEquipmentWindowChrome(
            parent, "Skill Equipment Window", "SKILL EQUIPMENT", "SKILL CONSTELLATION", runesActive: false, theme);

        // Left: Bust Silhouette + Tree Field (18 connectors + 12 diamond nodes) + Bottom Inspector
        RectTransform silNode = Node("Silhouette", c.LeftPane, true, 1f, 0.58f, 1f, 0.58f, 1f, 0.5f, -18f, 0f, 340f, 340f);
        Image silImg = AddImage(silNode, null, Image.Type.Simple, new Color(1f, 1f, 1f, 0.34f), raycast: false, preserveAspect: true);

        RectTransform treeField = Node("Tree Field", c.LeftPane, true, 0.5f, 0.59f, 0.5f, 0.59f, 0.5f, 0.5f, -135f, 10f, 560f, 390f);
        RectTransform linksGroup = Node("Connectors", treeField, true, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 560f, 390f);
        var linkRts = new RectTransform[18];
        for (int li = 0; li < 18; li++)
        {
            RectTransform ln = Node($"Link {li + 1}", linksGroup, true, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 120f, 2f);
            AddImage(ln, null, Image.Type.Simple, new Color(0.65f, 0.68f, 0.78f, 0.44f), raycast: false);
            linkRts[li] = ln;
        }

        RectTransform nodesGroup = Node("Nodes", treeField, true, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 560f, 390f);
        Vector2[] defaultCoords =
        {
            new(-150f,   0f), new( -40f,  88f), new( -40f, -88f), new(  72f,   0f),
            new( 185f,   0f), new(-150f, 110f), new(-150f,-110f), new(  72f, 110f),
            new(  72f,-110f), new(-245f,  56f), new(-245f, -56f), new(   0f,   0f)
        };
        var nBtns = new Button[12];
        var nAuras = new Image[12];
        var nFrames = new Image[12];
        var nIcons = new Image[12];
        var nLvs = new TMP_Text[12];
        var nSlots = new TMP_Text[12];

        for (int ni = 0; ni < 12; ni++)
        {
            Vector2 nc = defaultCoords[ni];
            RectTransform nd = Node($"Node {ni + 1}", nodesGroup, true, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, nc.x, nc.y, 88f, 88f);
            Image ndHit = AddImage(nd, null, Image.Type.Simple, new Color(0f, 0f, 0f, 0.001f), raycast: true);
            nBtns[ni] = AddButton(nd, ndHit, Selectable.Transition.None);

            RectTransform nAura = Node("Aura", nd, true, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 122f, 122f);
            nAuras[ni] = AddImage(nAura, theme.RadialAura, Image.Type.Simple, new Color(0.87f, 0.75f, 0.46f, 0f), raycast: false, preserveAspect: true);

            RectTransform nDia = Node("Diamond", nd, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            nFrames[ni] = AddImage(nDia, theme.SkillDiamond, Image.Type.Simple, new Color(0.58f, 0.62f, 0.72f, 0.85f), raycast: false, preserveAspect: true);

            RectTransform nIcon = Node("Icon", nd, true, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 42f, 42f);
            nIcons[ni] = AddImage(nIcon, theme.SkillMelee, Image.Type.Simple, Color.white, raycast: false, preserveAspect: true);

            RectTransform nLv = Node("Level Badge", nd, true, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 54f, 28f);
            nLvs[ni] = AddTMP(nLv, string.Empty, theme.FontDotum, 19f, FontStyles.Bold, new Color(0.76f, 0.24f, 0.28f, 1f), TextAlignmentOptions.Center, 0f, false);

            RectTransform nSlot = Node("Slot Badge", nd, true, 0.5f, 0f, 0.5f, 0f, 0.5f, 1f, 0f, 4f, 70f, 18f);
            nSlots[ni] = AddTMP(nSlot, string.Empty, theme.FontDotum, 11f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 1f), TextAlignmentOptions.Center, 1f, false);
        }

        RectTransform inspBox = Node("Inspector", c.LeftPane, true, 0f, 0f, 1f, 0f, 0.5f, 0f, 0f, 14f, -36f, 128f);
        AddImage(inspBox, theme.Fill, Image.Type.Sliced, new Color(0.045f, 0.052f, 0.075f, 0.90f), raycast: false);
        RectTransform inspBdr = Node("Frame", inspBox, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(inspBdr, theme.Border, Image.Type.Sliced, new Color(0.87f, 0.75f, 0.46f, 0.48f), raycast: false);
        RectTransform inspIcon = Node("Icon", inspBox, true, 0f, 0.5f, 0f, 0.5f, 0f, 0.5f, 18f, 12f, 46f, 46f);
        Image inspIconImg = AddImage(inspIcon, theme.SkillMelee, Image.Type.Simple, Color.white, raycast: false, preserveAspect: true);
        RectTransform inspTitle = Node("Title", inspBox, true, 0f, 1f, 1f, 1f, 0f, 1f, 78f, -12f, -96f, 26f);
        TMP_Text inspTitleTmp = AddTMP(inspTitle, "기사의 돌진", theme.FontDotum, 17f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Left, 0f, false);
        RectTransform inspDesc = Node("Description", inspBox, true, 0f, 0f, 1f, 1f, 0f, 1f, 78f, -42f, -96f, -68f);
        TMP_Text inspDescTmp = AddTMP(inspDesc, string.Empty, theme.FontDotum, 13f, FontStyles.Normal, new Color(0.78f, 0.80f, 0.86f, 0.94f), TextAlignmentOptions.TopLeft, 0f, true);
        RectTransform inspPrompt = Node("Prompt", inspBox, true, 0f, 0f, 1f, 0f, 0.5f, 0f, 0f, 8f, -36f, 22f);
        TMP_Text inspPromptTmp = AddTMP(inspPrompt, "오른쪽 슬롯 클릭 (또는 Q/W/E) 장착", theme.FontDotum, 12f, FontStyles.Normal, new Color(0.87f, 0.75f, 0.46f, 0.92f), TextAlignmentOptions.Center, 0.5f, false);

        // Right: Page Tabs + 3 Stacked Slot Cards + Footer
        RectTransform pgTabs = Node("Page Tabs", c.RightPane, true, 0f, 1f, 1f, 1f, 0.5f, 1f, 0f, -14f, -36f, 36f);
        var pgBtns = new Button[2];
        var pgLbls = new TMP_Text[2];
        var pgUls = new Image[2];
        for (int p = 0; p < 2; p++)
        {
            RectTransform pg = Node($"Page {p + 1} Tab", pgTabs, true, p == 0 ? 0f : 0.52f, 0f, p == 0 ? 0.48f : 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            Image pgFill = AddImage(pg, theme.Fill, Image.Type.Sliced, new Color(0.06f, 0.068f, 0.095f, 0.90f), raycast: true);
            pgBtns[p] = AddButton(pg, pgFill, Selectable.Transition.ColorTint);
            RectTransform pgLbl = Node("Label", pg, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            Color pgCol = p == 0 ? new Color(0.87f, 0.75f, 0.46f, 1f) : new Color(0.58f, 0.62f, 0.70f, 0.85f);
            pgLbls[p] = AddTMP(pgLbl, $"{p + 1} PAGE · Q W E", theme.FontDotum, 13f, FontStyles.Bold, pgCol, TextAlignmentOptions.Center, 1.5f, false);
            RectTransform pgUl = Node("Underline", pg, true, 0.06f, 0f, 0.94f, 0f, 0.5f, 0f, 0f, 1f, 0f, 3f);
            pgUls[p] = AddImage(pgUl, theme.Divider, Image.Type.Simple, new Color(0.87f, 0.75f, 0.46f, 0.95f), raycast: false);
        }

        RectTransform slotStack = Node("Slots", c.RightPane, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, -4f, -36f, -138f);
        string[] keyNames = { "Q", "W", "E" };
        var scBtns = new Button[3];
        var scFrames = new Image[3];
        var scIcons = new Image[3];
        var scKeys = new TMP_Text[3];
        var scNames = new TMP_Text[3];
        var scDescs = new TMP_Text[3];
        var scApRoots = new GameObject[3];
        var scApCosts = new TMP_Text[3];

        for (int ci = 0; ci < 3; ci++)
        {
            float ayMax = 1.0f - (ci * 0.34f);
            float ayMin = ayMax - 0.31f;
            RectTransform sc = Node($"Slot {ci + 1}", slotStack, true, 0f, ayMin, 1f, ayMax, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            Image scBg = AddImage(sc, theme.Fill, Image.Type.Sliced, new Color(0.055f, 0.062f, 0.090f, 0.94f), raycast: true);
            scBtns[ci] = AddButton(sc, scBg, Selectable.Transition.ColorTint);

            RectTransform scFrm = Node("Frame", sc, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            scFrames[ci] = AddImage(scFrm, theme.Border, Image.Type.Sliced, new Color(0.58f, 0.62f, 0.72f, 0.72f), raycast: false);

            RectTransform scIcon = Node("Icon", sc, true, 0f, 1f, 0f, 1f, 0f, 1f, 14f, -12f, 34f, 34f);
            scIcons[ci] = AddImage(scIcon, theme.SkillMelee, Image.Type.Simple, Color.white, raycast: false, preserveAspect: true);

            RectTransform scKey = Node("Key Tag", sc, true, 0f, 1f, 0f, 1f, 0f, 1f, 56f, -12f, 64f, 18f);
            scKeys[ci] = AddTMP(scKey, $"1P · {keyNames[ci]}", theme.FontDotum, 11f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 0.95f), TextAlignmentOptions.Left, 1f, false);

            RectTransform scName = Node("Name", sc, true, 0f, 1f, 1f, 1f, 0f, 1f, 56f, -30f, -108f, 26f);
            scNames[ci] = AddTMP(scName, "기사의 돌진", theme.FontDotum, 17f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Left, 0f, false);

            RectTransform scDesc = Node("Description", sc, true, 0f, 0f, 1f, 1f, 0f, 1f, 16f, -60f, -32f, -70f);
            scDescs[ci] = AddTMP(scDesc, string.Empty, theme.FontDotum, 12.5f, FontStyles.Normal, new Color(0.72f, 0.74f, 0.80f, 0.92f), TextAlignmentOptions.TopLeft, 0f, true);

            RectTransform apBadge = Node("AP Badge", sc, true, 1f, 1f, 1f, 1f, 0.5f, 0.5f, -14f, -14f, 42f, 42f);
            AddImage(apBadge, theme.SkillApDiamond, Image.Type.Simple, Color.white, raycast: false, preserveAspect: true);
            scApRoots[ci] = apBadge.gameObject;
            RectTransform apCost = Node("Cost", apBadge, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            scApCosts[ci] = AddTMP(apCost, "2", theme.FontDotum, 17f, FontStyles.Bold, new Color(0.96f, 0.96f, 1f, 1f), TextAlignmentOptions.Center, 0f, false);
        }

        RectTransform footer = Node("Footer", c.RightPane, true, 0f, 0f, 1f, 0f, 0.5f, 0f, 0f, 14f, -36f, 40f);
        RectTransform eqCnt = Node("Equipped Count", footer, true, 0f, 0f, 0.55f, 1f, 0f, 0.5f, 0f, 0f, 0f, 0f);
        TMP_Text eqCntTmp = AddTMP(eqCnt, "EQUIPPED  0 / 6", theme.FontDotum, 12.5f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 0.90f), TextAlignmentOptions.Left, 1.5f, false);

        RectTransform unq = Node("Unequip Button", footer, true, 1f, 0f, 1f, 1f, 1f, 0.5f, 0f, 0f, 128f, 0f);
        Image unqImg = AddImage(unq, theme.Fill, Image.Type.Sliced, new Color(0.08f, 0.03f, 0.05f, 0.90f), raycast: true);
        Button unqBtn = AddButton(unq, unqImg, Selectable.Transition.ColorTint);
        RectTransform unqBdr = Node("Frame", unq, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        Image unqBdrImg = AddImage(unqBdr, theme.Border, Image.Type.Sliced, new Color(0.76f, 0.24f, 0.28f, 0.88f), raycast: false);
        RectTransform unqLbl = Node("Label", unq, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        TMP_Text unqLblTmp = AddTMP(unqLbl, "UNEQUIP", theme.FontDotum, 12.5f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Center, 2f, false);

        // Component + SerializedObject 배선
        var ui = c.Root.AddComponent<FieldSkillWindowUI>();
        var so = new SerializedObject(ui);
        so.FindProperty("statsSummaryText").objectReferenceValue = c.StatsText;
        so.FindProperty("closeButton").objectReferenceValue = c.CloseButton;
        so.FindProperty("switchToRunesButton").objectReferenceValue = c.SwitchModeButton;
        BindMemberTabs(so, c);
        so.FindProperty("characterSilhouette").objectReferenceValue = silImg;

        SerializedProperty connProp = so.FindProperty("connectors");
        connProp.arraySize = 18;
        for (int i = 0; i < 18; i++)
            connProp.GetArrayElementAtIndex(i).objectReferenceValue = linkRts[i];

        SerializedProperty nodesProp = so.FindProperty("nodes");
        nodesProp.arraySize = 12;
        for (int i = 0; i < 12; i++)
        {
            SerializedProperty el = nodesProp.GetArrayElementAtIndex(i);
            el.FindPropertyRelative("button").objectReferenceValue = nBtns[i];
            el.FindPropertyRelative("aura").objectReferenceValue = nAuras[i];
            el.FindPropertyRelative("frame").objectReferenceValue = nFrames[i];
            el.FindPropertyRelative("icon").objectReferenceValue = nIcons[i];
            el.FindPropertyRelative("levelBadge").objectReferenceValue = nLvs[i];
            el.FindPropertyRelative("slotBadge").objectReferenceValue = nSlots[i];
        }

        so.FindProperty("inspectorIcon").objectReferenceValue = inspIconImg;
        so.FindProperty("inspectorTitleText").objectReferenceValue = inspTitleTmp;
        so.FindProperty("inspectorDescText").objectReferenceValue = inspDescTmp;
        so.FindProperty("actionPromptText").objectReferenceValue = inspPromptTmp;

        SerializedProperty pgProp = so.FindProperty("pageTabs");
        pgProp.arraySize = 2;
        for (int p = 0; p < 2; p++)
        {
            SerializedProperty el = pgProp.GetArrayElementAtIndex(p);
            el.FindPropertyRelative("button").objectReferenceValue = pgBtns[p];
            el.FindPropertyRelative("label").objectReferenceValue = pgLbls[p];
            el.FindPropertyRelative("underline").objectReferenceValue = pgUls[p];
        }

        so.FindProperty("equippedCountText").objectReferenceValue = eqCntTmp;
        so.FindProperty("unequipButton").objectReferenceValue = unqBtn;
        so.FindProperty("unequipBorder").objectReferenceValue = unqBdrImg;
        so.FindProperty("unequipLabel").objectReferenceValue = unqLblTmp;

        SerializedProperty scProp = so.FindProperty("slotCards");
        scProp.arraySize = 3;
        for (int ci = 0; ci < 3; ci++)
        {
            SerializedProperty el = scProp.GetArrayElementAtIndex(ci);
            el.FindPropertyRelative("button").objectReferenceValue = scBtns[ci];
            el.FindPropertyRelative("frame").objectReferenceValue = scFrames[ci];
            el.FindPropertyRelative("icon").objectReferenceValue = scIcons[ci];
            el.FindPropertyRelative("keyLabel").objectReferenceValue = scKeys[ci];
            el.FindPropertyRelative("nameText").objectReferenceValue = scNames[ci];
            el.FindPropertyRelative("descriptionText").objectReferenceValue = scDescs[ci];
            el.FindPropertyRelative("apBadgeRoot").objectReferenceValue = scApRoots[ci];
            el.FindPropertyRelative("apCostText").objectReferenceValue = scApCosts[ci];
        }

        so.FindProperty("nodeDiamondSprite").objectReferenceValue = theme.SkillDiamond;
        so.FindProperty("nodeLockedSprite").objectReferenceValue = theme.SkillLocked;
        so.FindProperty("meleeIconSprite").objectReferenceValue = theme.SkillMelee;
        so.FindProperty("bleedIconSprite").objectReferenceValue = theme.SkillBleed;
        so.FindProperty("flameBuffIconSprite").objectReferenceValue = theme.SkillFlameBuff;
        so.FindProperty("thunderThrustIconSprite").objectReferenceValue = theme.SkillThunderThrust;
        so.FindProperty("fireIconSprite").objectReferenceValue = theme.SkillFire;
        so.FindProperty("lightningIconSprite").objectReferenceValue = theme.SkillLightning;
        so.FindProperty("healIconSprite").objectReferenceValue = theme.SkillHeal;
        so.FindProperty("earthIconSprite").objectReferenceValue = theme.SkillEarth;
        so.FindProperty("davidSilhouetteSprite").objectReferenceValue = theme.PortraitDavid;
        so.FindProperty("teresSilhouetteSprite").objectReferenceValue = theme.PortraitTeres;
        so.ApplyModifiedPropertiesWithoutUndo();

        c.Root.SetActive(false);
        Undo.RegisterCreatedObjectUndo(c.Root, "Create Skill Equipment Window in Canvas");
        return ui;
    }

    // =========================================================================
    // 3. Battle Item Menu (BattleScene Canvas 직속 배치)
    // =========================================================================
    internal static BattleItemMenu BuildBattleItemMenuInCanvas(Transform canvasTransform, DarkFantasySceneUISync.ThemeSprites theme)
    {
        RectTransform root = Node("Battle Item Menu", canvasTransform, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(root, null, Image.Type.Simple, new Color(0.02f, 0.025f, 0.04f, 0.72f), raycast: true);

        RectTransform panel = Node("Panel", root, true, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 610f, 412f);
        AddImage(panel, theme.Fill, Image.Type.Sliced, new Color(0.035f, 0.040f, 0.058f, 0.94f), raycast: false);
        RectTransform pBorder = Node("Frame", panel, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(pBorder, theme.Border, Image.Type.Sliced, new Color(0.87f, 0.75f, 0.46f, 0.92f), raycast: false);

        RectTransform hTitle = Node("Title", panel, true, 0f, 1f, 1f, 1f, 0f, 1f, 28f, -20f, -56f, 32f);
        TMP_Text hTitleTmp = AddTMP(hTitle, "ITEMS", theme.FontBatang, 24f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 1f), TextAlignmentOptions.Left, 3.5f, false);
        RectTransform hSub = Node("Subtitle", panel, true, 0f, 1f, 1f, 1f, 0f, 1f, 28f, -54f, -56f, 22f);
        TMP_Text hSubTmp = AddTMP(hSub, "사용 즉시 효과가 적용되고 현재 턴이 종료됩니다", theme.FontDotum, 13.5f, FontStyles.Normal, new Color(0.75f, 0.77f, 0.84f, 0.90f), TextAlignmentOptions.Left, 0f, false);

        RectTransform div = Node("Divider", panel, true, 0f, 1f, 1f, 1f, 0.5f, 1f, 0f, -82f, -56f, 8f);
        AddImage(div, theme.Divider, Image.Type.Simple, new Color(0.87f, 0.75f, 0.46f, 0.60f), raycast: false);

        RectTransform list = Node("Entries", panel, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, -18f, -56f, -158f);
        AddVLayout(list, 10f, 0);

        RectTransform entTpl = Node("Entry Template", list, false, 0f, 1f, 1f, 1f, 0.5f, 1f, 0f, 0f, 0f, 70f);
        AddLayoutEl(entTpl, 70f);
        Image entFill = AddImage(entTpl, theme.Fill, Image.Type.Sliced, new Color(0.055f, 0.062f, 0.088f, 0.88f), raycast: true);
        AddButton(entTpl, entFill, Selectable.Transition.ColorTint);
        RectTransform entBdr = Node("Frame", entTpl, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(entBdr, theme.Border, Image.Type.Sliced, new Color(0.68f, 0.73f, 0.82f, 0.56f), raycast: false);
        RectTransform entIcon = Node("Icon", entTpl, true, 0f, 0.5f, 0f, 0.5f, 0f, 0.5f, 14f, 0f, 46f, 46f);
        AddImage(entIcon, theme.PotionHeal, Image.Type.Simple, Color.white, raycast: false, preserveAspect: true);
        RectTransform entTitle = Node("Title", entTpl, true, 0f, 1f, 1f, 1f, 0f, 1f, 72f, -10f, -180f, 26f);
        AddTMP(entTitle, "회복포션", theme.FontDotum, 18f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Left, 0f, false);
        RectTransform entDet = Node("Detail", entTpl, true, 0f, 0f, 1f, 1f, 0f, 1f, 72f, -38f, -180f, -48f);
        AddTMP(entDet, "설명", theme.FontDotum, 13f, FontStyles.Normal, new Color(0.75f, 0.77f, 0.83f, 0.95f), TextAlignmentOptions.Left, 0f, false);
        RectTransform entRight = Node("Right", entTpl, true, 1f, 0f, 1f, 1f, 1f, 0.5f, -18f, 0f, 102f, -12f);
        AddTMP(entRight, "x3", theme.FontDotum, 18f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 1f), TextAlignmentOptions.Right, 0f, false);

        RectTransform hint = Node("Hint", panel, true, 0f, 0f, 0.75f, 0f, 0f, 0f, 28f, 20f, 0f, 34f);
        TMP_Text hintTmp = AddTMP(hint, "[1-3] SELECT   ·   [ESC] BACK", theme.FontDotum, 12.5f, FontStyles.Normal, new Color(0.66f, 0.68f, 0.76f, 0.85f), TextAlignmentOptions.Left, 1.5f, false);

        RectTransform cancel = Node("Back Button", panel, true, 1f, 0f, 1f, 0f, 1f, 0f, -28f, 20f, 104f, 34f);
        Image cancelImg = AddImage(cancel, theme.KeyCap, Image.Type.Sliced, new Color(0.68f, 0.73f, 0.82f, 0.80f), raycast: true);
        Button cancelBtn = AddButton(cancel, cancelImg, Selectable.Transition.ColorTint);
        RectTransform cancelLbl = Node("Label", cancel, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        TMP_Text cancelLblTmp = AddTMP(cancelLbl, "BACK", theme.FontDotum, 13.5f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Center, 2f, false);

        var menu = root.gameObject.AddComponent<BattleItemMenu>();
        var so = new SerializedObject(menu);
        so.FindProperty("headerTitle").objectReferenceValue = hTitleTmp;
        so.FindProperty("headerSubtitle").objectReferenceValue = hSubTmp;
        so.FindProperty("hintText").objectReferenceValue = hintTmp;
        so.FindProperty("cancelButton").objectReferenceValue = cancelBtn;
        so.FindProperty("cancelLabel").objectReferenceValue = cancelLblTmp;
        so.FindProperty("entriesContainer").objectReferenceValue = list;
        so.FindProperty("entryTemplate").objectReferenceValue = entTpl.gameObject;
        so.FindProperty("healPotionSprite").objectReferenceValue = theme.PotionHeal;
        so.FindProperty("revivePotionSprite").objectReferenceValue = theme.PotionRevive;
        so.FindProperty("manaPotionSprite").objectReferenceValue = theme.PotionMana;
        so.ApplyModifiedPropertiesWithoutUndo();

        root.gameObject.SetActive(false);
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Create Battle Item Menu in Canvas");
        return menu;
    }

    // =========================================================================
    // 4. Battle Victory Overlay (BattleScene Canvas 직속 배치)
    // =========================================================================
    internal static BattleVictoryOverlay BuildBattleVictoryOverlayInCanvas(Transform canvasTransform, DarkFantasySceneUISync.ThemeSprites theme)
    {
        RectTransform root = Node("Battle Victory Overlay", canvasTransform, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        var rootCg = root.gameObject.AddComponent<CanvasGroup>();

        RectTransform vig = Node("Edge Vignette", root, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(vig, theme.Vignette, Image.Type.Simple, Color.white, raycast: true);

        // Left Column
        RectTransform left = Node("Left Column", root, true, 0f, 1f, 0f, 1f, 0f, 1f, 68f, -44f, 400f, 640f);
        RectTransform vTitle = Node("Victory Title", left, true, 0f, 1f, 0f, 1f, 0f, 1f, 0f, 0f, 360f, 56f);
        AddTMP(vTitle, "VICTORY", theme.FontBatang, 46f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 1f), TextAlignmentOptions.TopLeft, 5f, false);
        RectTransform tLine = Node("Title Divider", left, true, 0f, 1f, 0f, 1f, 0f, 1f, 0f, -60f, 340f, 10f);
        AddImage(tLine, theme.Divider, Image.Type.Simple, new Color(0.87f, 0.75f, 0.46f, 0.75f), raycast: false);

        RectTransform lootHdr = Node("Loot Header", left, true, 0f, 1f, 0f, 1f, 0f, 1f, 0f, -88f, 300f, 24f);
        AddTMP(lootHdr, "전투 전리품", theme.FontDotum, 17f, FontStyles.Normal, new Color(0.70f, 0.67f, 0.62f, 0.90f), TextAlignmentOptions.TopLeft, 0f, false);
        RectTransform lLine = Node("Loot Divider", left, true, 0f, 1f, 0f, 1f, 0f, 1f, 0f, -114f, 270f, 6f);
        AddImage(lLine, theme.Divider, Image.Type.Simple, new Color(1f, 1f, 1f, 0.35f), raycast: false);

        RectTransform runeCard = Node("Rune Loot Card", left, true, 0f, 1f, 0f, 1f, 0f, 1f, 0f, -128f, 328f, 108f);
        AddImage(runeCard, theme.Fill, Image.Type.Sliced, new Color(0.055f, 0.062f, 0.088f, 0.88f), raycast: false);
        RectTransform rcBdr = Node("Frame", runeCard, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(rcBdr, theme.Border, Image.Type.Sliced, new Color(0.87f, 0.75f, 0.46f, 0.88f), raycast: false);
        RectTransform rcIcon = Node("Icon", runeCard, true, 0f, 0.5f, 0f, 0.5f, 0f, 0.5f, 12f, 0f, 68f, 68f);
        Image rcIconImg = AddImage(rcIcon, theme.RuneCounter, Image.Type.Simple, Color.white, raycast: false, preserveAspect: true);
        RectTransform rcTag = Node("Tag", runeCard, true, 0f, 1f, 0f, 1f, 0f, 1f, 92f, -10f, 224f, 18f);
        AddTMP(rcTag, "신규 룬 획득", theme.FontDotum, 12f, FontStyles.Normal, new Color(0.96f, 0.81f, 0.42f, 1f), TextAlignmentOptions.TopLeft, 0f, false);
        RectTransform rcName = Node("Name", runeCard, true, 0f, 1f, 0f, 1f, 0f, 1f, 92f, -32f, 224f, 26f);
        TMP_Text rcNameTmp = AddTMP(rcName, "반격의 룬", theme.FontDotum, 18.5f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.TopLeft, 0f, false);
        RectTransform rcDesc = Node("Description", runeCard, true, 0f, 1f, 0f, 1f, 0f, 1f, 92f, -62f, 224f, 38f);
        TMP_Text rcDescTmp = AddTMP(rcDesc, string.Empty, theme.FontDotum, 12.5f, FontStyles.Normal, new Color(0.72f, 0.74f, 0.80f, 0.92f), TextAlignmentOptions.TopLeft, 0f, true);

        RectTransform expLoot = Node("Exp Loot Line", left, true, 0f, 1f, 0f, 1f, 0f, 1f, 4f, -128f, 300f, 26f);
        TMP_Text expLootTmp = AddTMP(expLoot, "◆  전투 경험치  +0 XP", theme.FontDotum, 16f, FontStyles.Normal, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.TopLeft, 0f, false);
        RectTransform lvUp = Node("Level Up Callout", left, true, 0f, 1f, 0f, 1f, 0f, 1f, 4f, -248f, 340f, 26f);
        TMP_Text lvUpTmp = AddTMP(lvUp, "★  파티 레벨 상승", theme.FontDotum, 16f, FontStyles.Bold, new Color(0.96f, 0.81f, 0.42f, 1f), TextAlignmentOptions.TopLeft, 0f, false);

        RectTransform defHdr = Node("Defeated Header", left, true, 0f, 1f, 0f, 1f, 0f, 1f, 0f, -296f, 300f, 24f);
        AddTMP(defHdr, "처치", theme.FontDotum, 17f, FontStyles.Normal, new Color(0.70f, 0.67f, 0.62f, 0.90f), TextAlignmentOptions.TopLeft, 0f, false);
        RectTransform defLine = Node("Defeated Divider", left, true, 0f, 1f, 0f, 1f, 0f, 1f, 0f, -322f, 270f, 6f);
        AddImage(defLine, theme.Divider, Image.Type.Simple, new Color(1f, 1f, 1f, 0.35f), raycast: false);

        RectTransform defList = Node("Defeated List", left, true, 0f, 1f, 0f, 1f, 0f, 1f, 4f, -336f, 320f, 260f);
        AddVLayout(defList, 4f, 0);
        RectTransform defTpl = Node("Defeated Entry Template", defList, false, 0f, 1f, 1f, 1f, 0f, 1f, 0f, 0f, 0f, 26f);
        AddLayoutEl(defTpl, 26f);
        AddTMP(defTpl, "◆  VAMPIRE", theme.FontDotum, 16f, FontStyles.Normal, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.TopLeft, 0f, false);

        // Right Column
        RectTransform right = Node("Right Column", root, true, 1f, 1f, 1f, 1f, 1f, 1f, -60f, -44f, 440f, 640f);
        RectTransform totExp = Node("Total Exp", right, true, 1f, 1f, 1f, 1f, 1f, 1f, 0f, -4f, 400f, 52f);
        TMP_Text totExpTmp = AddTMP(totExp, "150 경험치", theme.FontDotum, 24f, FontStyles.Normal, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Right, 0f, false);

        RectTransform partyBox = Node("Party Cards", right, true, 1f, 1f, 1f, 1f, 1f, 1f, -10f, -108f, 360f, 480f);
        AddVLayout(partyBox, 24f, 0);
        RectTransform pcTpl = Node("Party Card Template", partyBox, false, 0f, 1f, 1f, 1f, 1f, 1f, 0f, 0f, 336f, 118f);
        AddLayoutEl(pcTpl, 118f);
        AddImage(pcTpl, theme.Fill, Image.Type.Sliced, new Color(0.055f, 0.062f, 0.088f, 0.88f), raycast: false);
        RectTransform pcBdr = Node("Frame", pcTpl, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(pcBdr, theme.Border, Image.Type.Sliced, new Color(0.68f, 0.73f, 0.82f, 0.52f), raycast: false);

        RectTransform pFrame = Node("Portrait Frame", pcTpl, true, 0f, 1f, 0f, 1f, 0f, 1f, -38f, -14f, 88f, 88f);
        AddImage(pFrame, theme.Fill, Image.Type.Sliced, new Color(0.08f, 0.08f, 0.11f, 0.96f), raycast: false);
        RectTransform pfBdr = Node("Frame", pFrame, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(pfBdr, theme.Border, Image.Type.Sliced, new Color(0.87f, 0.75f, 0.46f, 0.92f), raycast: false);
        RectTransform pImgNode = Node("Portrait", pFrame, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, -8f, -8f);
        AddImage(pImgNode, null, Image.Type.Simple, Color.white, raycast: false, preserveAspect: true);

        RectTransform pcName = Node("Name", pcTpl, true, 0f, 1f, 0f, 1f, 0f, 1f, 64f, -10f, 200f, 26f);
        AddTMP(pcName, "DAVID", theme.FontDotum, 19f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.TopLeft, 0f, false);
        RectTransform pcHp = Node("Hp Text", pcTpl, true, 0f, 1f, 0f, 1f, 0f, 1f, 160f, -14f, 160f, 20f);
        AddTMP(pcHp, "150 / 150", theme.FontDotum, 13f, FontStyles.Normal, new Color(0.70f, 0.67f, 0.62f, 0.92f), TextAlignmentOptions.TopRight, 0f, false);
        RectTransform pcHpBar = Node("Hp Bar", pcTpl, true, 0f, 1f, 0f, 1f, 0f, 1f, 64f, -40f, 256f, 7f);
        AddImage(pcHpBar, null, Image.Type.Simple, new Color(0.14f, 0.14f, 0.18f, 0.90f), raycast: false);
        RectTransform pcHpFill = Node("Fill", pcHpBar, true, 0f, 0f, 1f, 1f, 0f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(pcHpFill, null, Image.Type.Simple, new Color(0.76f, 0.17f, 0.22f, 1f), raycast: false);

        RectTransform pcLv = Node("Level", pcTpl, true, 0f, 1f, 0f, 1f, 0f, 1f, 64f, -54f, 170f, 22f);
        AddTMP(pcLv, "레벨 1", theme.FontDotum, 14f, FontStyles.Normal, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.TopLeft, 0f, false);
        RectTransform pcExpR = Node("Exp Ratio", pcTpl, true, 0f, 1f, 0f, 1f, 0f, 1f, 160f, -56f, 160f, 20f);
        AddTMP(pcExpR, "0 / 10", theme.FontDotum, 12f, FontStyles.Normal, new Color(0.70f, 0.67f, 0.62f, 0.92f), TextAlignmentOptions.TopRight, 0f, false);
        RectTransform pcExpBar = Node("Exp Bar", pcTpl, true, 0f, 1f, 0f, 1f, 0f, 1f, 64f, -79f, 256f, 4f);
        AddImage(pcExpBar, null, Image.Type.Simple, new Color(0.14f, 0.14f, 0.18f, 0.90f), raycast: false);
        RectTransform pcExpFill = Node("Fill", pcExpBar, true, 0f, 0f, 0.5f, 1f, 0f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(pcExpFill, null, Image.Type.Simple, new Color(0.87f, 0.75f, 0.46f, 1f), raycast: false);

        RectTransform pcRune = Node("Rune Badge", pcTpl, true, 0f, 1f, 0f, 1f, 0f, 1f, 64f, -90f, 266f, 20f);
        AddTMP(pcRune, "◆  장착 룬 없음", theme.FontDotum, 12.5f, FontStyles.Normal, new Color(0.58f, 0.55f, 0.60f, 0.85f), TextAlignmentOptions.TopLeft, 0f, false);

        // Bottom Stats Box
        RectTransform sBox = Node("Stats Box", root, true, 0.5f, 0f, 0.5f, 0f, 0.5f, 0f, 0f, 36f, 490f, 112f);
        AddImage(sBox, theme.Fill, Image.Type.Sliced, new Color(0.04f, 0.04f, 0.07f, 0.82f), raycast: false);
        RectTransform sBdr = Node("Frame", sBox, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(sBdr, theme.Border, Image.Type.Sliced, new Color(0.68f, 0.73f, 0.82f, 0.45f), raycast: false);

        TMP_Text vHighDmg = AddVictoryStatPair(sBox, "Highest Damage", "최고 피해", 28f, -14f, theme);
        TMP_Text vTotDealt = AddVictoryStatPair(sBox, "Total Dealt", "준 피해", 28f, -45f, theme);
        TMP_Text vTotTaken = AddVictoryStatPair(sBox, "Total Taken", "받은 피해", 28f, -76f, theme);
        TMP_Text vTime = AddVictoryStatPair(sBox, "Elapsed Time", "시간", 268f, -14f, theme);
        TMP_Text vParry = AddVictoryStatPair(sBox, "Parry Count", "쳐내기 성공", 268f, -45f, theme);
        TMP_Text vDodge = AddVictoryStatPair(sBox, "Dodge Count", "회피 성공", 268f, -76f, theme);

        // Continue Prompt
        RectTransform cPrompt = Node("Continue Prompt", root, true, 1f, 0f, 1f, 0f, 1f, 0f, -62f, 44f, 240f, 44f);
        var cPulse = cPrompt.gameObject.AddComponent<CanvasGroup>();
        Image cpImg = AddImage(cPrompt, null, Image.Type.Simple, new Color(0f, 0f, 0f, 0.001f), raycast: true);
        Button cpBtn = AddButton(cPrompt, cpImg, Selectable.Transition.None);
        RectTransform keyF = Node("Key Cap", cPrompt, true, 0f, 1f, 0f, 1f, 0f, 1f, 0f, -6f, 32f, 32f);
        AddImage(keyF, theme.KeyCap, Image.Type.Sliced, new Color(0.87f, 0.75f, 0.46f, 0.95f), raycast: false);
        RectTransform keyFTxt = Node("Key Label", keyF, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddTMP(keyFTxt, "F", theme.FontDotum, 16f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 1f), TextAlignmentOptions.Center, 0f, false);
        RectTransform cpLbl = Node("Label", cPrompt, true, 0f, 1f, 0f, 1f, 0f, 1f, 44f, -4f, 210f, 36f);
        AddTMP(cpLbl, "계속하기 (필드로 복귀)", theme.FontDotum, 17.5f, FontStyles.Normal, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Left, 0f, false);

        var vo = root.gameObject.AddComponent<BattleVictoryOverlay>();
        var so = new SerializedObject(vo);
        so.FindProperty("rootCanvasGroup").objectReferenceValue = rootCg;
        so.FindProperty("runeLootCard").objectReferenceValue = runeCard.gameObject;
        so.FindProperty("runeLootIcon").objectReferenceValue = rcIconImg;
        so.FindProperty("runeLootNameText").objectReferenceValue = rcNameTmp;
        so.FindProperty("runeLootDescText").objectReferenceValue = rcDescTmp;
        so.FindProperty("expLootLineText").objectReferenceValue = expLootTmp;
        so.FindProperty("levelUpCalloutText").objectReferenceValue = lvUpTmp;
        so.FindProperty("defeatedListContainer").objectReferenceValue = defList;
        so.FindProperty("defeatedEntryTemplate").objectReferenceValue = defTpl.gameObject;
        so.FindProperty("totalExpText").objectReferenceValue = totExpTmp;
        so.FindProperty("partyCardContainer").objectReferenceValue = partyBox;
        so.FindProperty("partyCardTemplate").objectReferenceValue = pcTpl.gameObject;
        so.FindProperty("statHighestDamage").objectReferenceValue = vHighDmg;
        so.FindProperty("statTotalDamageDealt").objectReferenceValue = vTotDealt;
        so.FindProperty("statTotalDamageTaken").objectReferenceValue = vTotTaken;
        so.FindProperty("statTime").objectReferenceValue = vTime;
        so.FindProperty("statParryCount").objectReferenceValue = vParry;
        so.FindProperty("statDodgeCount").objectReferenceValue = vDodge;
        so.FindProperty("continueButton").objectReferenceValue = cpBtn;
        so.FindProperty("promptPulseGroup").objectReferenceValue = cPulse;
        so.FindProperty("counterRuneSprite").objectReferenceValue = theme.RuneCounter;
        so.FindProperty("impactRuneSprite").objectReferenceValue = theme.RuneImpact;
        so.FindProperty("shotRuneSprite").objectReferenceValue = theme.RuneShot;
        so.ApplyModifiedPropertiesWithoutUndo();

        root.gameObject.SetActive(false);
        Undo.RegisterCreatedObjectUndo(root.gameObject, "Create Battle Victory Overlay in Canvas");
        return vo;
    }

    // =========================================================================
    // 5. Battle Free Aim Overlay (BattleScene Canvas 직속 배치)
    // =========================================================================
    internal static BattleFreeAimUI BuildFreeAimOverlayInCanvas(Transform canvasTransform, DarkFantasySceneUISync.ThemeSprites theme)
    {
        BattleFreeAimUI ui = BattleFreeAimUI.CreateInCanvas(canvasTransform, theme.FontDotum);
        if (ui != null)
            Undo.RegisterCreatedObjectUndo(ui.gameObject, "Create Free Aim Overlay in Canvas");
        return ui;
    }

    // =========================================================================
    // 6. Status Badges (적 체력바 하단 & 아군 상태창 상단 공용 캔버스 빌더)
    // =========================================================================
    private const int StatusBadgeSlotCount = 6;

    internal static bool EnsureEnemyStatusBadgesInCanvas(
        SerializedObject mgrSo, RectTransform enemyRoot, DarkFantasySceneUISync.ThemeSprites theme)
    {
        Vector2 anchor = new Vector2(1f, 0f);
        Vector2 pos = new Vector2(0f, -8f);
        if (enemyRoot != null && enemyRoot.Find("HP Bar") is RectTransform hpBar)
        {
            anchor.x = hpBar.anchorMax.x;
            pos.x = Mathf.Approximately(hpBar.anchorMin.x, hpBar.anchorMax.x)
                ? hpBar.anchoredPosition.x + hpBar.sizeDelta.x * (1f - hpBar.pivot.x)
                : hpBar.offsetMax.x;
        }

        return EnsureStatusBadgesRowInCanvas(
            mgrSo, enemyRoot, theme,
            "enemyStatusBarRoot", "enemyStatusBadges", "enemyStatusReadout",
            anchor, new Vector2(1f, 1f), pos, 44f, 8f, rightToLeft: true);
    }

    internal static bool EnsureAllyStatusBadgesInCanvas(
        SerializedObject statusSo, RectTransform cardRoot, DarkFantasySceneUISync.ThemeSprites theme)
    {
        return EnsureStatusBadgesRowInCanvas(
            statusSo, cardRoot, theme,
            "statusBarRoot", "statusBadges", "statusText",
            new Vector2(0.5f, 1f), new Vector2(0.5f, 0f), new Vector2(0f, 6f), 36f, 6f, rightToLeft: false);
    }

    private static bool EnsureStatusBadgesRowInCanvas(
        SerializedObject targetSo, RectTransform parentRoot, DarkFantasySceneUISync.ThemeSprites theme,
        string barRootPropName, string badgesPropName, string legacyTextPropName,
        Vector2 anchor, Vector2 pivot, Vector2 anchoredPos, float slotSize, float spacing, bool rightToLeft)
    {
        if (targetSo == null || parentRoot == null) return false;
        bool changed = false;

        Transform legacyStrip = parentRoot.Find("Status Strip");
        if (legacyStrip != null)
        {
            Undo.DestroyObjectImmediate(legacyStrip.gameObject);
            changed = true;
        }
        SerializedProperty stripProp = targetSo.FindProperty(legacyTextPropName);
        if (stripProp != null && stripProp.objectReferenceValue != null)
        {
            stripProp.objectReferenceValue = null;
            changed = true;
        }

        Transform badgesTf = parentRoot.Find("Status Badges");
        bool layoutValid = badgesTf != null &&
            badgesTf.childCount == StatusBadgeSlotCount &&
            badgesTf.GetComponent<HorizontalLayoutGroup>() != null;
        if (badgesTf != null && !layoutValid)
        {
            Undo.DestroyObjectImmediate(badgesTf.gameObject);
            badgesTf = null;
            changed = true;
        }

        if (badgesTf == null)
        {
            RectTransform bar = Node("Status Badges", parentRoot, false,
                anchor.x, anchor.y, anchor.x, anchor.y, pivot.x, pivot.y, anchoredPos.x, anchoredPos.y, 0f, slotSize);
            var hlg = bar.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = spacing;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var csf = bar.gameObject.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            float iconSize = Mathf.Round(slotSize * 0.62f);
            float pillW = Mathf.Round(slotSize * 0.44f);
            float pillH = Mathf.Round(slotSize * 0.36f);
            float turnsFontSize = slotSize >= 40f ? 12.5f : 11.5f;

            for (int i = 0; i < StatusBadgeSlotCount; i++)
            {
                RectTransform slot = Node($"Badge {i + 1}", bar, false, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, slotSize, slotSize);
                AddImage(slot, theme.Fill, Image.Type.Sliced, new Color(0.055f, 0.062f, 0.088f, 0.94f), raycast: false);

                RectTransform frame = Node("Frame", slot, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
                AddImage(frame, theme.Border, Image.Type.Sliced, new Color(0.60f, 0.52f, 0.35f, 0.88f), raycast: false);

                RectTransform iconRt = Node("Icon", slot, true, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 1f, iconSize, iconSize);
                AddImage(iconRt, theme.SkillFire, Image.Type.Simple, Color.white, raycast: false, preserveAspect: true);

                RectTransform pill = Node("Turns Pill", slot, true, 1f, 0f, 1f, 0f, 1f, 0f, -2f, 2f, pillW, pillH);
                AddImage(pill, theme.Fill, Image.Type.Sliced, new Color(0.025f, 0.028f, 0.042f, 0.95f), raycast: false);

                RectTransform turnsRt = Node("Turns", pill, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
                AddTMP(turnsRt, "3", theme.FontDotum, turnsFontSize, FontStyles.Bold, new Color(0.94f, 0.91f, 0.84f, 1f), TextAlignmentOptions.Center, 0f, false);
            }

            Undo.RegisterCreatedObjectUndo(bar.gameObject, "Create Status Badges in Canvas");
            badgesTf = bar;
            changed = true;
        }

        if (badgesTf is RectTransform barRt)
        {
            if ((barRt.anchorMin - anchor).sqrMagnitude > 0.0001f ||
                (barRt.anchorMax - anchor).sqrMagnitude > 0.0001f ||
                (barRt.pivot - pivot).sqrMagnitude > 0.0001f ||
                (barRt.anchoredPosition - anchoredPos).sqrMagnitude > 0.1f)
            {
                barRt.anchorMin = anchor;
                barRt.anchorMax = anchor;
                barRt.pivot = pivot;
                barRt.anchoredPosition = anchoredPos;
                EditorUtility.SetDirty(barRt);
                changed = true;
            }
        }
        if (badgesTf.TryGetComponent<HorizontalLayoutGroup>(out HorizontalLayoutGroup existingHlg))
        {
            TextAnchor align = rightToLeft ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter;
            if (existingHlg.childAlignment != align || existingHlg.reverseArrangement != rightToLeft)
            {
                existingHlg.childAlignment = align;
                existingHlg.reverseArrangement = rightToLeft;
                EditorUtility.SetDirty(existingHlg);
                changed = true;
            }
        }

        changed |= AssignRef(targetSo.FindProperty(barRootPropName), badgesTf.gameObject);

        SerializedProperty badgesProp = targetSo.FindProperty(badgesPropName);
        if (badgesProp != null && badgesProp.isArray)
        {
            if (badgesProp.arraySize != StatusBadgeSlotCount)
            {
                badgesProp.arraySize = StatusBadgeSlotCount;
                changed = true;
            }
            for (int i = 0; i < StatusBadgeSlotCount; i++)
            {
                Transform slot = badgesTf.GetChild(i);
                SerializedProperty el = badgesProp.GetArrayElementAtIndex(i);
                Image borderImg = slot.Find("Frame")?.GetComponent<Image>();
                Image iconImg = slot.Find("Icon")?.GetComponent<Image>();
                TMP_Text turnsTmp = slot.Find("Turns Pill/Turns")?.GetComponent<TMP_Text>();
                if (turnsTmp != null && theme.FontDotum != null && turnsTmp.font != theme.FontDotum)
                {
                    turnsTmp.font = theme.FontDotum;
                    EditorUtility.SetDirty(turnsTmp);
                    changed = true;
                }

                changed |= AssignRef(el.FindPropertyRelative("root"), slot.gameObject);
                changed |= AssignRef(el.FindPropertyRelative("border"), borderImg);
                changed |= AssignRef(el.FindPropertyRelative("icon"), iconImg);
                changed |= AssignRef(el.FindPropertyRelative("turnsText"), turnsTmp);
            }
        }

        changed |= AssignRef(targetSo.FindProperty("statusBurnSprite"), theme.SkillFire);
        changed |= AssignRef(targetSo.FindProperty("statusBleedSprite"), theme.SkillBleed);
        changed |= AssignRef(targetSo.FindProperty("statusShockSprite"), theme.SkillLightning);
        changed |= AssignRef(targetSo.FindProperty("statusConfusionSprite"), theme.StatusConfusion);
        changed |= AssignRef(targetSo.FindProperty("statusAttackBuffSprite"), theme.SkillFlameBuff);
        changed |= AssignRef(targetSo.FindProperty("statusRegenSprite"), theme.SkillHeal);

        return changed;
    }

    // =========================================================================
    // 7. Field Healing Feedback (FieldScene Field HUD 직속 배치)
    // =========================================================================
    internal static bool EnsureFieldHealingFeedbackInCanvas(
        SerializedObject mgrSo, Transform fieldHudTransform, DarkFantasySceneUISync.ThemeSprites theme)
    {
        if (mgrSo == null || fieldHudTransform == null) return false;
        bool changed = false;

        Transform auraTf = fieldHudTransform.Find("Healing Aura Flash");
        if (auraTf == null)
        {
            RectTransform auraRt = Node("Healing Aura Flash", fieldHudTransform, false, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            AddImage(auraRt, theme.Vignette, Image.Type.Simple, new Color(0.28f, 0.80f, 0.58f, 0f), raycast: false);
            Undo.RegisterCreatedObjectUndo(auraRt.gameObject, "Create Healing Aura Flash in Canvas");
            auraTf = auraRt;
            changed = true;
        }
        Image auraImg = auraTf.GetComponent<Image>();
        if (auraImg != null && theme.Vignette != null && auraImg.sprite != theme.Vignette)
        {
            auraImg.sprite = theme.Vignette;
            auraImg.raycastTarget = false;
            EditorUtility.SetDirty(auraImg);
            changed = true;
        }
        changed |= AssignRef(mgrSo.FindProperty("healingAuraFlash"), auraImg);

        Transform noticeTf = fieldHudTransform.Find("Healing Rest Notice");
        if (noticeTf != null && noticeTf.GetComponent<UIPanelTransition>() == null)
        {
            Undo.DestroyObjectImmediate(noticeTf.gameObject);
            noticeTf = null;
            changed = true;
        }

        if (noticeTf == null)
        {
            RectTransform notice = Node("Healing Rest Notice", fieldHudTransform, false, 0.5f, 1f, 0.5f, 1f, 0.5f, 1f, 0f, -28f, 460f, 86f);
            AddImage(notice, theme.Fill, Image.Type.Sliced, new Color(0.045f, 0.062f, 0.066f, 0.94f), raycast: false);

            RectTransform frame = Node("Frame", notice, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            AddImage(frame, theme.Border, Image.Type.Sliced, new Color(0.45f, 0.84f, 0.65f, 0.90f), raycast: false);

            RectTransform div = Node("Divider", notice, true, 0f, 1f, 1f, 1f, 0.5f, 1f, 0f, -44f, -64f, 6f);
            AddImage(div, theme.Divider, Image.Type.Simple, new Color(0.87f, 0.77f, 0.52f, 0.65f), raycast: false);

            RectTransform titleRt = Node("Title", notice, true, 0f, 1f, 1f, 1f, 0.5f, 1f, 0f, -12f, -36f, 28f);
            AddTMP(titleRt, "성소의 축복", theme.FontBatang, 21f, FontStyles.Bold, new Color(0.87f, 0.77f, 0.52f, 1f), TextAlignmentOptions.Center, 3f, false);

            RectTransform detailRt = Node("Detail", notice, true, 0f, 0f, 1f, 0f, 0.5f, 0f, 0f, 12f, -36f, 22f);
            AddTMP(detailRt, "파티 전원 체력 및 포션이 회복되었습니다", theme.FontDotum, 13.5f, FontStyles.Normal, new Color(0.88f, 0.92f, 0.89f, 0.96f), TextAlignmentOptions.Center, 0f, false);

            notice.gameObject.AddComponent<UIPanelTransition>();
            Undo.RegisterCreatedObjectUndo(notice.gameObject, "Create Healing Rest Notice in Canvas");
            noticeTf = notice;
            changed = true;
        }

        TMP_Text titleTmp = noticeTf.Find("Title")?.GetComponent<TMP_Text>();
        TMP_Text detailTmp = noticeTf.Find("Detail")?.GetComponent<TMP_Text>();
        changed |= AssignRef(mgrSo.FindProperty("healingRestNotice"), noticeTf as RectTransform);
        changed |= AssignRef(mgrSo.FindProperty("healingRestTitle"), titleTmp);
        changed |= AssignRef(mgrSo.FindProperty("healingRestDetail"), detailTmp);

        return changed;
    }

    // =========================================================================
    // 8. Battle Target Prompt (BattleScene Canvas 직속 배치)
    // =========================================================================
    internal static bool EnsureTargetPromptInCanvas(
        SerializedObject mgrSo, Transform canvasTransform, DarkFantasySceneUISync.ThemeSprites theme)
    {
        if (mgrSo == null || canvasTransform == null) return false;
        bool changed = false;

        Transform promptTf = canvasTransform.Find("Target Prompt");
        if (promptTf != null && promptTf.GetComponent<UIPanelTransition>() == null)
        {
            Undo.DestroyObjectImmediate(promptTf.gameObject);
            promptTf = null;
            changed = true;
        }

        if (promptTf == null)
        {
            RectTransform root = Node("Target Prompt", canvasTransform, false, 0.5f, 0f, 0.5f, 0f, 0.5f, 0f, 0f, 185f, 620f, 102f);
            AddImage(root, theme.Fill, Image.Type.Sliced, new Color(0.038f, 0.044f, 0.064f, 0.94f), raycast: true);

            RectTransform frame = Node("Frame", root, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            AddImage(frame, theme.Border, Image.Type.Sliced, new Color(0.87f, 0.75f, 0.46f, 0.90f), raycast: false);

            RectTransform actionRt = Node("Action Label", root, true, 0f, 1f, 1f, 1f, 0.5f, 1f, 0f, -11f, -44f, 20f);
            AddTMP(actionRt, "스킬 이름", theme.FontDotum, 13.5f, FontStyles.Bold, new Color(0.87f, 0.77f, 0.52f, 0.95f), TextAlignmentOptions.Left, 1.2f, false);

            RectTransform targetRt = Node("Target Name", root, true, 0f, 1f, 1f, 1f, 0.5f, 1f, 0f, -33f, -44f, 26f);
            AddTMP(targetRt, "▶  TARGET", theme.FontBatang, 19.5f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Left, 2f, false);

            RectTransform div = Node("Divider", root, true, 0f, 0f, 1f, 0f, 0.5f, 0f, 0f, 40f, -44f, 6f);
            AddImage(div, theme.Divider, Image.Type.Simple, new Color(0.87f, 0.77f, 0.52f, 0.55f), raycast: false);

            RectTransform hintRt = Node("Hint", root, true, 0f, 0f, 1f, 0f, 0f, 0f, 22f, 9f, -248f, 26f);
            AddTMP(hintRt, "[A / D · 클릭] 대상 전환   ·   [F] 실행   ·   [ESC] 취소", theme.FontDotum, 12.5f, FontStyles.Normal, new Color(0.70f, 0.73f, 0.80f, 0.92f), TextAlignmentOptions.Left, 0.5f, false);

            RectTransform confirmRt = Node("Confirm Button", root, true, 1f, 0f, 1f, 0f, 1f, 0f, -124f, 8f, 96f, 28f);
            Image confirmImg = AddImage(confirmRt, theme.KeyCap, Image.Type.Sliced, new Color(0.87f, 0.75f, 0.46f, 0.90f), raycast: true);
            AddButton(confirmRt, confirmImg, Selectable.Transition.ColorTint);
            RectTransform confirmLbl = Node("Label", confirmRt, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            AddTMP(confirmLbl, "[F] 실행", theme.FontDotum, 12.5f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Center, 1f, false);

            RectTransform cancelRt = Node("Cancel Button", root, true, 1f, 0f, 1f, 0f, 1f, 0f, -22f, 8f, 94f, 28f);
            Image cancelImg = AddImage(cancelRt, theme.KeyCap, Image.Type.Sliced, new Color(0.68f, 0.73f, 0.82f, 0.78f), raycast: true);
            AddButton(cancelRt, cancelImg, Selectable.Transition.ColorTint);
            RectTransform cancelLbl = Node("Label", cancelRt, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            AddTMP(cancelLbl, "[ESC] 취소", theme.FontDotum, 12.5f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Center, 1f, false);

            root.gameObject.AddComponent<UIPanelTransition>();
            Undo.RegisterCreatedObjectUndo(root.gameObject, "Create Target Prompt in Canvas");
            promptTf = root;
            changed = true;
        }
        else if (promptTf is RectTransform existingRt)
        {
            Vector2 desiredPos = new Vector2(0f, 185f);
            Vector2 desiredSize = new Vector2(620f, 102f);
            if ((existingRt.anchoredPosition - desiredPos).sqrMagnitude > 0.1f ||
                (existingRt.sizeDelta - desiredSize).sqrMagnitude > 0.1f)
            {
                existingRt.anchoredPosition = desiredPos;
                existingRt.sizeDelta = desiredSize;
                EditorUtility.SetDirty(existingRt);
                changed = true;
            }
        }

        Image borderImg = promptTf.Find("Frame")?.GetComponent<Image>();
        TMP_Text actionTmp = promptTf.Find("Action Label")?.GetComponent<TMP_Text>();
        TMP_Text targetTmp = promptTf.Find("Target Name")?.GetComponent<TMP_Text>();
        TMP_Text hintTmp = promptTf.Find("Hint")?.GetComponent<TMP_Text>();
        Button confirmBtn = promptTf.Find("Confirm Button")?.GetComponent<Button>();
        Button cancelBtn = promptTf.Find("Cancel Button")?.GetComponent<Button>();

        changed |= AssignRef(mgrSo.FindProperty("targetPromptRoot"), promptTf.gameObject);
        changed |= AssignRef(mgrSo.FindProperty("targetPromptBorder"), borderImg);
        changed |= AssignRef(mgrSo.FindProperty("targetActionLabel"), actionTmp);
        changed |= AssignRef(mgrSo.FindProperty("targetNameLabel"), targetTmp);
        changed |= AssignRef(mgrSo.FindProperty("targetHintLabel"), hintTmp);
        changed |= AssignRef(mgrSo.FindProperty("targetConfirmButton"), confirmBtn);
        changed |= AssignRef(mgrSo.FindProperty("targetCancelButton"), cancelBtn);

        return changed;
    }

    // =========================================================================
    // 9. Character Window Stat Allocator (FieldScene Canvas 직속 배치)
    // =========================================================================
    internal static bool EnsureCharacterStatAllocatorInCanvas(
        SerializedObject mgrSo, Transform parentRoot, DarkFantasySceneUISync.ThemeSprites theme)
    {
        if (mgrSo == null || parentRoot == null) return false;
        bool changed = false;

        Transform allocTf = parentRoot.Find("Stat Allocator");
        if (allocTf != null && allocTf.Find("Rows")?.childCount != 4)
        {
            Undo.DestroyObjectImmediate(allocTf.gameObject);
            allocTf = null;
            changed = true;
        }

        if (allocTf == null)
        {
            RectTransform root = Node("Stat Allocator", parentRoot, true, 0.65f, 0.195f, 0.98f, 0.425f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            AddImage(root, theme.Fill, Image.Type.Sliced, new Color(0.055f, 0.062f, 0.088f, 0.94f), raycast: false);

            RectTransform frame = Node("Frame", root, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            AddImage(frame, theme.Border, Image.Type.Sliced, new Color(0.60f, 0.52f, 0.35f, 0.88f), raycast: false);

            RectTransform titleRt = Node("Title", root, true, 0f, 1f, 0.52f, 1f, 0f, 1f, 16f, -10f, 0f, 22f);
            AddTMP(titleRt, "스탯 강화", theme.FontBatang, 15f, FontStyles.Bold, new Color(0.87f, 0.77f, 0.52f, 1f), TextAlignmentOptions.Left, 1.5f, false);

            RectTransform ptsRt = Node("Points", root, true, 0.48f, 1f, 1f, 1f, 1f, 1f, -16f, -10f, 0f, 22f);
            AddTMP(ptsRt, "잔여 포인트  0", theme.FontDotum, 13.5f, FontStyles.Bold, new Color(0.87f, 0.77f, 0.52f, 1f), TextAlignmentOptions.Right, 0f, false);

            RectTransform div = Node("Divider", root, true, 0f, 1f, 1f, 1f, 0.5f, 1f, 0f, -34f, -28f, 5f);
            AddImage(div, theme.Divider, Image.Type.Simple, new Color(0.60f, 0.52f, 0.35f, 0.65f), raycast: false);

            RectTransform rowsRt = Node("Rows", root, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, -19f, -24f, -46f);
            var vlg = rowsRt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            string[] names = { "Vitality Row", "Power Row", "Defense Row", "Luck Row" };
            for (int i = 0; i < 4; i++)
            {
                RectTransform row = Node(names[i], rowsRt, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
                RectTransform lbl = Node("Label", row, true, 0f, 0f, 0.64f, 1f, 0f, 0.5f, 4f, 0f, 0f, 0f);
                AddTMP(lbl, names[i], theme.FontDotum, 13f, FontStyles.Normal, new Color(0.94f, 0.91f, 0.84f, 1f), TextAlignmentOptions.Left, 0f, false);

                RectTransform val = Node("Value", row, true, 0.64f, 0f, 0.79f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
                AddTMP(val, "0", theme.FontDotum, 14f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Right, 0f, false);

                RectTransform btnRt = Node("Add Button", row, true, 0.82f, 0.1f, 1f, 0.9f, 1f, 0.5f, 0f, 0f, 0f, 0f);
                Image btnImg = AddImage(btnRt, theme.KeyCap, Image.Type.Sliced, new Color(0.68f, 0.73f, 0.82f, 0.78f), raycast: true);
                AddButton(btnRt, btnImg, Selectable.Transition.ColorTint);

                RectTransform btnLbl = Node("Label", btnRt, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
                AddTMP(btnLbl, "+1", theme.FontDotum, 12f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Center, 0f, false);

                RectTransform flashRt = Node("Flash", row, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
                flashRt.SetAsFirstSibling();
                AddImage(flashRt, null, Image.Type.Simple, new Color(0.92f, 0.80f, 0.45f, 0f), raycast: false);

                RectTransform deltaRt = Node("Delta", row, true, 0.36f, 0f, 0.80f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
                AddTMP(deltaRt, string.Empty, theme.FontDotum, 12.5f, FontStyles.Bold, new Color(0.95f, 0.85f, 0.45f, 0f), TextAlignmentOptions.Right, 0f, false);
            }

            Undo.RegisterCreatedObjectUndo(root.gameObject, "Create Character Stat Allocator in Canvas");
            allocTf = root;
            changed = true;
        }

        TMP_Text pointsTmp = allocTf.Find("Points")?.GetComponent<TMP_Text>();
        changed |= AssignRef(mgrSo.FindProperty("statPointsText"), pointsTmp);

        SerializedProperty rowsProp = mgrSo.FindProperty("statRows");
        Transform rowsContainer = allocTf.Find("Rows");
        if (rowsProp != null && rowsProp.isArray && rowsContainer != null && rowsContainer.childCount == 4)
        {
            if (rowsProp.arraySize != 4)
            {
                rowsProp.arraySize = 4;
                changed = true;
            }
            for (int i = 0; i < 4; i++)
            {
                Transform row = rowsContainer.GetChild(i);
                Transform flashTf = row.Find("Flash");
                if (flashTf == null)
                {
                    RectTransform flashRt = Node("Flash", row, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
                    flashRt.SetAsFirstSibling();
                    AddImage(flashRt, null, Image.Type.Simple, new Color(0.92f, 0.80f, 0.45f, 0f), raycast: false);
                    Undo.RegisterCreatedObjectUndo(flashRt.gameObject, "Create Stat Row Flash");
                    flashTf = flashRt;
                    changed = true;
                }

                Transform deltaTf = row.Find("Delta");
                if (deltaTf == null)
                {
                    RectTransform deltaRt = Node("Delta", row, true, 0.36f, 0f, 0.80f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
                    AddTMP(deltaRt, string.Empty, theme.FontDotum, 12.5f, FontStyles.Bold, new Color(0.95f, 0.85f, 0.45f, 0f), TextAlignmentOptions.Right, 0f, false);
                    Undo.RegisterCreatedObjectUndo(deltaRt.gameObject, "Create Stat Row Delta");
                    deltaTf = deltaRt;
                    changed = true;
                }

                SerializedProperty el = rowsProp.GetArrayElementAtIndex(i);
                changed |= AssignRef(el.FindPropertyRelative("labelText"), row.Find("Label")?.GetComponent<TMP_Text>());
                changed |= AssignRef(el.FindPropertyRelative("valueText"), row.Find("Value")?.GetComponent<TMP_Text>());
                changed |= AssignRef(el.FindPropertyRelative("addButton"), row.Find("Add Button")?.GetComponent<Button>());
                changed |= AssignRef(el.FindPropertyRelative("addLabel"), row.Find("Add Button/Label")?.GetComponent<TMP_Text>());
                changed |= AssignRef(el.FindPropertyRelative("flashImage"), flashTf.GetComponent<Image>());
                changed |= AssignRef(el.FindPropertyRelative("deltaText"), deltaTf.GetComponent<TMP_Text>());
            }
        }

        return changed;
    }

    // =========================================================================
    // 10. Floating Damage & Heal Popups (BattleScene Canvas 직속 배치)
    // =========================================================================
    private const int DamagePopupSlotCount = 16;

    internal static bool EnsureDamagePopupsInCanvas(
        SerializedObject mgrSo, Transform gamePanelTransform, DarkFantasySceneUISync.ThemeSprites theme)
    {
        if (mgrSo == null || gamePanelTransform == null) return false;
        bool changed = false;

        Transform containerTf = gamePanelTransform.Find("Damage Popups");
        if (containerTf != null && containerTf.childCount != DamagePopupSlotCount)
        {
            Undo.DestroyObjectImmediate(containerTf.gameObject);
            containerTf = null;
            changed = true;
        }

        if (containerTf == null)
        {
            RectTransform root = Node("Damage Popups", gamePanelTransform, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
            for (int i = 0; i < DamagePopupSlotCount; i++)
            {
                RectTransform p = Node($"Popup {i + 1}", root, false, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f, 0f, 0f, 260f, 60f);
                AddTMP(p, "0", theme.FontBatang, 32f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center, 1f, false);
                var shadow = p.gameObject.AddComponent<Shadow>();
                shadow.effectColor = new Color(0.03f, 0.03f, 0.05f, 0.92f);
                shadow.effectDistance = new Vector2(1.6f, -1.6f);
            }

            Undo.RegisterCreatedObjectUndo(root.gameObject, "Create Damage Popups in Battle Canvas");
            containerTf = root;
            changed = true;
        }

        SerializedProperty popupsProp = mgrSo.FindProperty("damagePopupTexts");
        if (popupsProp != null && popupsProp.isArray)
        {
            if (popupsProp.arraySize != DamagePopupSlotCount)
            {
                popupsProp.arraySize = DamagePopupSlotCount;
                changed = true;
            }
            for (int i = 0; i < DamagePopupSlotCount; i++)
            {
                TMP_Text tmp = containerTf.GetChild(i).GetComponent<TMP_Text>();
                if (tmp != null && theme.FontBatang != null && tmp.font != theme.FontBatang)
                {
                    tmp.font = theme.FontBatang;
                    EditorUtility.SetDirty(tmp);
                    changed = true;
                }
                changed |= AssignRef(popupsProp.GetArrayElementAtIndex(i), tmp);
            }
        }

        return changed;
    }

    private static bool AssignRef(SerializedProperty prop, UnityEngine.Object value)
    {
        if (prop == null || prop.objectReferenceValue == value) return false;
        prop.objectReferenceValue = value;
        return true;
    }

    // =========================================================================
    // Shared Chrome & Primitive Helpers
    // =========================================================================
    private static EquipmentChromeRefs BuildEquipmentWindowChrome(
        Transform parent, string rootName, string titleText, string leftTitleText,
        bool runesActive, DarkFantasySceneUISync.ThemeSprites theme)
    {
        RectTransform root = Node(rootName, parent, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(root, theme.Backdrop, Image.Type.Simple, new Color(0.65f, 0.65f, 0.72f, 1f), raycast: true);

        // Tier 1 Header
        RectTransform header = Node("Header", root, true, 0.05f, 0.945f, 0.95f, 0.945f, 0.5f, 1f, 0f, 0f, 0f, 58f);
        RectTransform title = Node("Title", header, true, 0f, 0f, 0.25f, 1f, 0f, 0.5f, 0f, 0f, 0f, 0f);
        AddTMP(title, titleText, theme.FontBatang, 25f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 0.96f), TextAlignmentOptions.Left, 3.5f, false);

        RectTransform modeTabs = Node("Mode Tabs", header, true, 0.265f, 0.14f, 0.455f, 0.86f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        Button switchBtn = null;
        BuildModeTab(modeTabs, "Runes Mode Tab", "RUNES", 0f, 0.48f, runesActive, theme, ref switchBtn);
        BuildModeTab(modeTabs, "Skills Mode Tab", "SKILLS", 0.52f, 1f, !runesActive, theme, ref switchBtn);

        RectTransform back = Node("Back Button", header, true, 0.875f, 0.17f, 1f, 0.83f, 1f, 0.5f, 0f, 0f, 0f, 0f);
        Image backImg = AddImage(back, theme.KeyCap, Image.Type.Sliced, new Color(0.68f, 0.73f, 0.82f, 0.75f), raycast: true);
        Button closeBtn = AddButton(back, backImg, Selectable.Transition.ColorTint);
        RectTransform backLbl = Node("Label", back, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddTMP(backLbl, "ESC  BACK", theme.FontDotum, 13f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Center, 1.5f, false);

        RectTransform div = Node("Divider", root, true, 0.05f, 0.945f, 0.95f, 0.945f, 0.5f, 1f, 0f, -58f, 0f, 8f);
        AddImage(div, theme.Divider, Image.Type.Simple, new Color(0.87f, 0.75f, 0.46f, 0.65f), raycast: false);

        // Tier 2 Character Sub-Bar
        RectTransform charBar = Node("Character Bar", root, true, 0.05f, 0.945f, 0.95f, 0.945f, 0.5f, 1f, 0f, -70f, 0f, 44f);
        AddImage(charBar, theme.Fill, Image.Type.Sliced, new Color(0.025f, 0.028f, 0.042f, 0.68f), raycast: false);
        RectTransform bottomLine = Node("Bottom Line", charBar, true, 0f, 0f, 1f, 0f, 0.5f, 0f, 0f, 0f, 0f, 1.5f);
        AddImage(bottomLine, null, Image.Type.Simple, new Color(0.56f, 0.60f, 0.68f, 0.30f), raycast: false);

        RectTransform charTabs = Node("Character Tabs", charBar, true, 0.006f, 0.1f, 0.215f, 0.9f, 0f, 0.5f, 0f, 0f, 0f, 0f);
        (Button dBtn, TMP_Text dLbl, Image dUl) = BuildCharTab(charTabs, "David Tab", "DAVID", 0f, 0.48f, true, theme);
        (Button tBtn, TMP_Text tLbl, Image tUl) = BuildCharTab(charTabs, "Teres Tab", "TERES", 0.52f, 1f, false, theme);

        RectTransform stats = Node("Stats", charBar, true, 0.25f, 0f, 0.99f, 1f, 1f, 0.5f, 0f, 0f, 0f, 0f);
        TMP_Text statsTmp = AddTMP(stats, "LV.1 · HP 150/150 · ATK 12 · SPD 200", theme.FontDotum, 14f, FontStyles.Normal, new Color(0.72f, 0.74f, 0.80f, 0.94f), TextAlignmentOptions.Right, 0f, false);

        // Unified Left & Right Panels
        string leftName = runesActive ? "Rune List" : "Skill Constellation";
        RectTransform leftPane = Node(leftName, root, true, 0.05f, 0.06f, 0.56f, 0.815f, 0f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(leftPane, theme.Fill, Image.Type.Sliced, new Color(0.03f, 0.033f, 0.048f, 0.78f), raycast: false);
        RectTransform lpBdr = Node("Frame", leftPane, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(lpBdr, theme.Border, Image.Type.Sliced, new Color(0.56f, 0.60f, 0.68f, 0.44f), raycast: false);
        RectTransform lTitle = Node("Title", leftPane, true, 0f, 1f, 1f, 1f, 0f, 1f, 20f, -14f, -40f, 34f);
        AddTMP(lTitle, leftTitleText, theme.FontBatang, 14f, FontStyles.Bold, new Color(0.87f, 0.75f, 0.46f, 0.95f), TextAlignmentOptions.Left, 3f, false);

        string rightName = runesActive ? "Rune Slots" : "Skill Slots";
        RectTransform rightPane = Node(rightName, root, true, 0.58f, 0.06f, 0.95f, 0.815f, 1f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(rightPane, theme.Fill, Image.Type.Sliced, new Color(0.03f, 0.033f, 0.048f, 0.78f), raycast: false);
        RectTransform rpBdr = Node("Frame", rightPane, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(rpBdr, theme.Border, Image.Type.Sliced, new Color(0.68f, 0.73f, 0.82f, 0.54f), raycast: false);

        return new EquipmentChromeRefs(
            root.gameObject, leftPane, rightPane, switchBtn, closeBtn,
            dBtn, dLbl, dUl, tBtn, tLbl, tUl, statsTmp);
    }

    private static void BuildModeTab(
        RectTransform parent, string name, string label, float axMin, float axMax,
        bool isActive, DarkFantasySceneUISync.ThemeSprites theme, ref Button switchOut)
    {
        RectTransform tab = Node(name, parent, true, axMin, 0f, axMax, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        Image fill = AddImage(tab, theme.Fill, Image.Type.Sliced,
            isActive ? new Color(0.08f, 0.09f, 0.13f, 0.94f) : new Color(0.04f, 0.045f, 0.068f, 0.78f),
            raycast: !isActive);
        if (!isActive)
            switchOut = AddButton(tab, fill, Selectable.Transition.ColorTint);

        RectTransform frame = Node("Frame", tab, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddImage(frame, theme.Border, Image.Type.Sliced,
            isActive ? new Color(0.87f, 0.75f, 0.46f, 0.85f) : new Color(0.45f, 0.49f, 0.58f, 0.40f), raycast: false);

        RectTransform lbl = Node("Label", tab, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        AddTMP(lbl, label, theme.FontDotum, 13.5f, FontStyles.Bold,
            isActive ? new Color(0.87f, 0.75f, 0.46f, 1f) : new Color(0.58f, 0.62f, 0.70f, 0.88f),
            TextAlignmentOptions.Center, 1.8f, false);

        if (isActive)
        {
            RectTransform ul = Node("Underline", tab, true, 0.08f, 0f, 0.92f, 0f, 0.5f, 0f, 0f, 2f, 0f, 3f);
            AddImage(ul, theme.Divider, Image.Type.Simple, new Color(0.87f, 0.75f, 0.46f, 0.95f), raycast: false);
        }
    }

    private static (Button, TMP_Text, Image) BuildCharTab(
        RectTransform parent, string name, string label, float axMin, float axMax,
        bool defaultActive, DarkFantasySceneUISync.ThemeSprites theme)
    {
        RectTransform tab = Node(name, parent, true, axMin, 0f, axMax, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        Image fill = AddImage(tab, theme.Fill, Image.Type.Sliced, new Color(0.055f, 0.062f, 0.090f, 0.86f), raycast: true);
        Button btn = AddButton(tab, fill, Selectable.Transition.ColorTint);
        RectTransform lbl = Node("Label", tab, true, 0f, 0f, 1f, 1f, 0.5f, 0.5f, 0f, 0f, 0f, 0f);
        TMP_Text tmp = AddTMP(lbl, label, theme.FontDotum, 15f, FontStyles.Bold,
            defaultActive ? new Color(0.95f, 0.92f, 0.86f, 1f) : new Color(0.55f, 0.58f, 0.65f, 0.85f),
            TextAlignmentOptions.Center, 2.2f, false);
        RectTransform ul = Node("Underline", tab, true, 0.08f, 0f, 0.92f, 0f, 0.5f, 0f, 0f, 2f, 0f, 3.5f);
        Image ulImg = AddImage(ul, theme.Divider, Image.Type.Simple, new Color(0.87f, 0.75f, 0.46f, 0.95f), raycast: false);
        return (btn, tmp, ulImg);
    }

    private static void BindMemberTabs(SerializedObject so, EquipmentChromeRefs c)
    {
        SerializedProperty tabsProp = so.FindProperty("memberTabs");
        tabsProp.arraySize = 2;

        SerializedProperty t0 = tabsProp.GetArrayElementAtIndex(0);
        t0.FindPropertyRelative("button").objectReferenceValue = c.DavidTabBtn;
        t0.FindPropertyRelative("label").objectReferenceValue = c.DavidTabLabel;
        t0.FindPropertyRelative("underline").objectReferenceValue = c.DavidTabUnderline;

        SerializedProperty t1 = tabsProp.GetArrayElementAtIndex(1);
        t1.FindPropertyRelative("button").objectReferenceValue = c.TeresTabBtn;
        t1.FindPropertyRelative("label").objectReferenceValue = c.TeresTabLabel;
        t1.FindPropertyRelative("underline").objectReferenceValue = c.TeresTabUnderline;
    }

    private static TMP_Text AddVictoryStatPair(
        RectTransform parent, string title, string labelText, float x, float y, DarkFantasySceneUISync.ThemeSprites theme)
    {
        RectTransform ln = Node($"{title} Label", parent, true, 0f, 1f, 0f, 1f, 0f, 1f, x, y, 115f, 24f);
        AddTMP(ln, labelText, theme.FontDotum, 15.5f, FontStyles.Normal, new Color(0.70f, 0.67f, 0.62f, 0.92f), TextAlignmentOptions.Left, 0f, false);
        RectTransform vn = Node($"{title} Value", parent, true, 0f, 1f, 0f, 1f, 0f, 1f, x + 100f, y, 96f, 24f);
        return AddTMP(vn, "0", theme.FontDotum, 17f, FontStyles.Bold, new Color(0.95f, 0.92f, 0.86f, 1f), TextAlignmentOptions.Right, 0f, false);
    }

    private static RectTransform Node(
        string name, Transform parent, bool active,
        float axMin, float ayMin, float axMax, float ayMax,
        float px, float py, float posX, float posY, float sizeX, float sizeY)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = new Vector2(axMin, ayMin);
        rt.anchorMax = new Vector2(axMax, ayMax);
        rt.pivot = new Vector2(px, py);
        rt.anchoredPosition = new Vector2(posX, posY);
        rt.sizeDelta = new Vector2(sizeX, sizeY);
        if (!active) go.SetActive(false);
        return rt;
    }

    private static Image AddImage(RectTransform rt, Sprite sprite, Image.Type type, Color color, bool raycast, bool preserveAspect = false)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.type = type;
        img.color = color;
        img.raycastTarget = raycast;
        img.preserveAspect = preserveAspect;
        return img;
    }

    private static Button AddButton(RectTransform rt, Graphic targetGraphic, Selectable.Transition transition)
    {
        var btn = rt.gameObject.AddComponent<Button>();
        btn.navigation = new Navigation { mode = Navigation.Mode.None };
        btn.transition = transition;
        btn.targetGraphic = targetGraphic;
        btn.colors = new ColorBlock
        {
            normalColor = Color.white,
            highlightedColor = new Color(1.15f, 1.09f, 0.95f, 1f),
            pressedColor = new Color(0.84f, 0.80f, 0.76f, 1f),
            selectedColor = Color.white,
            disabledColor = new Color(0.5f, 0.5f, 0.56f, 0.65f),
            colorMultiplier = 1f,
            fadeDuration = 0.1f
        };
        return btn;
    }

    private static TMP_Text AddTMP(
        RectTransform rt, string text, TMP_FontAsset font, float size, FontStyles style,
        Color color, TextAlignmentOptions alignment, float spacing, bool wrap)
    {
        var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        if (font != null) tmp.font = font;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.characterSpacing = spacing;
        tmp.textWrappingMode = wrap ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void AddVLayout(RectTransform rt, float spacing, int pad)
    {
        var v = rt.gameObject.AddComponent<VerticalLayoutGroup>();
        v.padding = new RectOffset(pad, pad, pad, pad);
        v.spacing = spacing;
        v.childControlWidth = true;
        v.childControlHeight = false;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
    }

    private static void AddLayoutEl(RectTransform rt, float prefHeight)
    {
        var le = rt.gameObject.AddComponent<LayoutElement>();
        le.preferredHeight = prefHeight;
        le.layoutPriority = 1;
    }
}

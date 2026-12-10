using System;
using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// FieldScene / BattleScene의 Canvas UI를 다크 판타지(Rune Window) 톤으로 통일하고
/// 프리팹 언팩 배치 및 하이어라키 구조를 자동 정리합니다.
/// </summary>
[InitializeOnLoad]
public static class DarkFantasySceneUISync
{
    private const string FiligreeFillPath = "Assets/7. Art/UI/DarkFantasy/UI_FiligreeFill.png";
    private const string FiligreeBorderPath = "Assets/7. Art/UI/DarkFantasy/UI_FiligreeBorder.png";
    private const string KeyCapPath = "Assets/7. Art/UI/DarkFantasy/UI_KeyCap.png";
    private const string DividerCrestPath = "Assets/7. Art/UI/DarkFantasy/UI_DividerCrest.png";
    private const string InkBannerPath = "Assets/7. Art/UI/DarkFantasy/UI_InkBanner.png";
    private const string RadialAuraPath = "Assets/7. Art/UI/DarkFantasy/UI_RadialAura.png";
    private const string VignettePath = "Assets/7. Art/UI/DarkFantasy/UI_Vignette.png";
    private const string BackdropPath = "Assets/7. Art/UI/Watercolor/Black Paper Character Backdrop.png";
    private const string FontBatangPath = "Assets/7. Art/Fonts/KoPubWorld/KoPubWorld Batang Medium SDF.asset";
    private const string FontDotumPath = "Assets/7. Art/Fonts/KoPubWorld/KoPubWorld Dotum Medium SDF.asset";
    private const string RuneCounterPath = "Assets/7. Art/UI/Runes/Rune_Counter.png";
    private const string RuneImpactPath = "Assets/7. Art/UI/Runes/Rune_Impact.png";
    private const string RuneShotPath = "Assets/7. Art/UI/Runes/Rune_Shot.png";
    private const string RuneEmptyPath = "Assets/7. Art/UI/Runes/Rune_EmptySocket.png";
    private const string RuneLockedPath = "Assets/7. Art/UI/Runes/Rune_LockedSocket.png";
    private const string PotionHealPath = "Assets/7. Art/UI/Items/Potion_Heal.png";
    private const string PotionRevivePath = "Assets/7. Art/UI/Items/Potion_Revive.png";
    private const string PotionManaPath = "Assets/7. Art/UI/Items/Potion_Mana.png";
    private const string SkillDiamondPath = "Assets/7. Art/UI/Skills/Skill_NodeDiamond.png";
    private const string SkillLockedPath = "Assets/7. Art/UI/Skills/Skill_NodeLocked.png";
    private const string SkillApDiamondPath = "Assets/7. Art/UI/Skills/Skill_ApDiamond.png";
    private const string SkillMeleePath = "Assets/7. Art/UI/Skills/Skill_IconMelee.png";
    private const string SkillFirePath = "Assets/7. Art/UI/Skills/Skill_IconFire.png";
    private const string SkillLightningPath = "Assets/7. Art/UI/Skills/Skill_IconLightning.png";
    private const string SkillHealPath = "Assets/7. Art/UI/Skills/Skill_IconHeal.png";
    private const string SkillEarthPath = "Assets/7. Art/UI/Skills/Skill_IconEarth.png";
    private const string SkillBleedPath = "Assets/7. Art/UI/Skills/Skill_IconBleed.png";
    private const string SkillFlameBuffPath = "Assets/7. Art/UI/Skills/Skill_IconFlameBuff.png";
    private const string SkillThunderThrustPath = "Assets/7. Art/UI/Skills/Skill_IconThunderThrust.png";
    private const string PortraitDavidPath = "Assets/7. Art/UI/Skills/Portrait_David_Skill.png";
    private const string PortraitTeresPath = "Assets/7. Art/UI/Skills/Portrait_Teres_Skill.png";
    private const string StatusConfusionPath = "Assets/7. Art/UI/Statuses/Status_Confusion.png";

    private static readonly Color ObsidianBackdrop = new(0.039f, 0.043f, 0.063f, 0.96f);
    private static readonly Color PanelFill = new(0.055f, 0.062f, 0.088f, 0.94f);
    private static readonly Color CardFill = new(0.075f, 0.084f, 0.118f, 0.93f);
    private static readonly Color TrackFill = new(0.032f, 0.036f, 0.052f, 0.94f);
    private static readonly Color GoldBright = new(0.87f, 0.77f, 0.52f, 1f);
    private static readonly Color GoldBorder = new(0.60f, 0.52f, 0.35f, 0.88f);
    private static readonly Color SteelBorder = new(0.36f, 0.41f, 0.49f, 0.78f);
    private static readonly Color TextPrimary = new(0.94f, 0.91f, 0.84f, 1f);
    private static readonly Color TextMuted = new(0.62f, 0.65f, 0.72f, 1f);
    private static readonly Color CrimsonAccent = new(0.66f, 0.17f, 0.24f, 1f);
    private static readonly Color ArcanaTeal = new(0.24f, 0.56f, 0.54f, 1f);

    internal class ThemeSprites
    {
        public TMP_FontAsset FontBatang;
        public TMP_FontAsset FontDotum;
        public Sprite Fill;
        public Sprite Border;
        public Sprite KeyCap;
        public Sprite Divider;
        public Sprite InkBanner;
        public Sprite RadialAura;
        public Sprite Vignette;
        public Sprite Backdrop;
        public Sprite RuneCounter;
        public Sprite RuneImpact;
        public Sprite RuneShot;
        public Sprite RuneEmpty;
        public Sprite RuneLocked;
        public Sprite PotionHeal;
        public Sprite PotionRevive;
        public Sprite PotionMana;
        public Sprite SkillDiamond;
        public Sprite SkillLocked;
        public Sprite SkillApDiamond;
        public Sprite SkillMelee;
        public Sprite SkillFire;
        public Sprite SkillLightning;
        public Sprite SkillHeal;
        public Sprite SkillEarth;
        public Sprite SkillBleed;
        public Sprite SkillFlameBuff;
        public Sprite SkillThunderThrust;
        public Sprite PortraitDavid;
        public Sprite PortraitTeres;
        public Sprite StatusConfusion;

        public static ThemeSprites Load() => new()
        {
            FontBatang = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontBatangPath),
            FontDotum = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontDotumPath),
            Fill = AssetDatabase.LoadAssetAtPath<Sprite>(FiligreeFillPath),
            Border = AssetDatabase.LoadAssetAtPath<Sprite>(FiligreeBorderPath),
            KeyCap = AssetDatabase.LoadAssetAtPath<Sprite>(KeyCapPath),
            Divider = AssetDatabase.LoadAssetAtPath<Sprite>(DividerCrestPath),
            InkBanner = AssetDatabase.LoadAssetAtPath<Sprite>(InkBannerPath),
            RadialAura = AssetDatabase.LoadAssetAtPath<Sprite>(RadialAuraPath),
            Vignette = AssetDatabase.LoadAssetAtPath<Sprite>(VignettePath),
            Backdrop = AssetDatabase.LoadAssetAtPath<Sprite>(BackdropPath),
            RuneCounter = AssetDatabase.LoadAssetAtPath<Sprite>(RuneCounterPath),
            RuneImpact = AssetDatabase.LoadAssetAtPath<Sprite>(RuneImpactPath),
            RuneShot = AssetDatabase.LoadAssetAtPath<Sprite>(RuneShotPath),
            RuneEmpty = AssetDatabase.LoadAssetAtPath<Sprite>(RuneEmptyPath),
            RuneLocked = AssetDatabase.LoadAssetAtPath<Sprite>(RuneLockedPath),
            PotionHeal = AssetDatabase.LoadAssetAtPath<Sprite>(PotionHealPath),
            PotionRevive = AssetDatabase.LoadAssetAtPath<Sprite>(PotionRevivePath),
            PotionMana = AssetDatabase.LoadAssetAtPath<Sprite>(PotionManaPath),
            SkillDiamond = AssetDatabase.LoadAssetAtPath<Sprite>(SkillDiamondPath),
            SkillLocked = AssetDatabase.LoadAssetAtPath<Sprite>(SkillLockedPath),
            SkillApDiamond = AssetDatabase.LoadAssetAtPath<Sprite>(SkillApDiamondPath),
            SkillMelee = AssetDatabase.LoadAssetAtPath<Sprite>(SkillMeleePath),
            SkillFire = AssetDatabase.LoadAssetAtPath<Sprite>(SkillFirePath),
            SkillLightning = AssetDatabase.LoadAssetAtPath<Sprite>(SkillLightningPath),
            SkillHeal = AssetDatabase.LoadAssetAtPath<Sprite>(SkillHealPath),
            SkillEarth = AssetDatabase.LoadAssetAtPath<Sprite>(SkillEarthPath),
            SkillBleed = AssetDatabase.LoadAssetAtPath<Sprite>(SkillBleedPath),
            SkillFlameBuff = AssetDatabase.LoadAssetAtPath<Sprite>(SkillFlameBuffPath),
            SkillThunderThrust = AssetDatabase.LoadAssetAtPath<Sprite>(SkillThunderThrustPath),
            PortraitDavid = AssetDatabase.LoadAssetAtPath<Sprite>(PortraitDavidPath),
            PortraitTeres = AssetDatabase.LoadAssetAtPath<Sprite>(PortraitTeresPath),
            StatusConfusion = AssetDatabase.LoadAssetAtPath<Sprite>(StatusConfusionPath),
        };
    }

    private const int SyncVersion = 13;
    private const string SyncVersionPrefKey = "ProjectC_DarkFantasyUISyncVersion";
    private static bool s_isSyncing;

    static DarkFantasySceneUISync()
    {
        EditorApplication.delayCall += SyncIfEditorIdle;
        EditorSceneManager.sceneOpened += OnSceneOpened;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        if (s_isSyncing) return;
        SyncIfEditorIdle();
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (s_isSyncing) return;
        if (state == PlayModeStateChange.ExitingEditMode && !EditorApplication.isCompiling)
        {
            SyncNow();
        }
        else if (state == PlayModeStateChange.EnteredEditMode)
        {
            EditorApplication.delayCall += SyncIfEditorIdle;
        }
    }

    [MenuItem("Tools/ProjectC/Sync & Unify All UI")]
    public static void SyncNow()
    {
        if (s_isSyncing) return;
        s_isSyncing = true;
        try
        {
            var theme = ThemeSprites.Load();
            SyncFieldScene(theme);
            SyncBattleScene(theme);
        }
        finally
        {
            s_isSyncing = false;
        }
    }

    [MenuItem("Tools/ProjectC/Unify Both Scenes & Save")]
    public static void SyncAndSaveBothScenes()
    {
        if (s_isSyncing || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        SyncAndSaveBothScenesInternal();
    }

    private static void SyncAndSaveBothScenesInternal()
    {
        if (s_isSyncing) return;
        s_isSyncing = true;
        try
        {
            EditorPrefs.SetInt(SyncVersionPrefKey, SyncVersion);
            string activePath = SceneManager.GetActiveScene().path;
            var theme = ThemeSprites.Load();

            // 현재 열려 있는 씬을 먼저 동기화·저장해 dirty 상태로 인한 OpenScene 충돌을 방지
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid())
            {
                SyncFieldScene(theme);
                SyncBattleScene(theme);
                if (activeScene.isDirty && !string.IsNullOrEmpty(activeScene.path))
                {
                    EditorSceneManager.SaveScene(activeScene);
                    Debug.Log($"[DarkFantasySceneUISync] Saved active scene: {activeScene.path} (v{SyncVersion})");
                }
            }

            foreach (string scenePath in new[]
            {
                "Assets/1. Scenes/FieldScene.unity",
                "Assets/1. Scenes/BattleScene.unity"
            })
            {
                if (scenePath == activePath || AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null) continue;
                Scene sc = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                SyncFieldScene(theme);
                SyncBattleScene(theme);
                EditorSceneManager.SaveScene(sc);
                Debug.Log($"[DarkFantasySceneUISync] Synced & saved scene: {scenePath} (v{SyncVersion})");
            }

            if (!string.IsNullOrEmpty(activePath) && SceneManager.GetActiveScene().path != activePath)
                EditorSceneManager.OpenScene(activePath, OpenSceneMode.Single);
        }
        finally
        {
            s_isSyncing = false;
        }
    }

    private static void SyncIfEditorIdle()
    {
        if (s_isSyncing || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            return;

        if (EditorPrefs.GetInt(SyncVersionPrefKey, 0) < SyncVersion)
        {
            SyncAndSaveBothScenesInternal();
            return;
        }

        SyncNow();
    }

    // =========================================================================
    // Field Scene
    // =========================================================================
    private static void SyncFieldScene(ThemeSprites theme)
    {
        var mgr = Object.FindAnyObjectByType<FieldUIManager>(FindObjectsInactive.Include);
        if (mgr == null) return;

        bool changed = false;
        var so = new SerializedObject(mgr);

        var charPanel = GetObj<RectTransform>(so, "characterPanel");
        Canvas rootCanvas = charPanel != null
            ? charPanel.GetComponentInParent<Canvas>(true)?.rootCanvas
            : mgr.GetComponentInParent<Canvas>(true)?.rootCanvas ?? Object.FindAnyObjectByType<Canvas>(FindObjectsInactive.Include);
        Transform fieldHudTransform = charPanel != null && charPanel.parent != null
            ? charPanel.parent
            : rootCanvas != null ? (rootCanvas.transform.Find("Field HUD") ?? rootCanvas.transform) : null;
        Transform searchScope = rootCanvas != null ? rootCanvas.transform : fieldHudTransform;

        // 1. Rune Equipment Window (Field HUD 하위 Canvas 직속 생성) 및 구형/중복 하이어라키 업그레이드
        if (fieldHudTransform != null)
        {
            var allRunes = Object.FindObjectsByType<FieldRuneLoadoutUI>(FindObjectsInactive.Include);
            FieldRuneLoadoutUI existing = null;
            for (int i = 0; i < allRunes.Length; i++)
            {
                var cand = allRunes[i];
                if (cand == null) continue;
                if (existing == null && !NeedsRuneWindowUpgrade(cand.transform))
                {
                    existing = cand;
                }
                else
                {
                    Undo.DestroyObjectImmediate(cand.gameObject);
                    changed = true;
                }
            }

            if (existing == null)
            {
                existing = DarkFantasyCanvasUIBuilder.BuildRuneEquipmentWindowInCanvas(fieldHudTransform, theme);
                if (existing != null) changed = true;
            }
            else
            {
                changed |= UnpackIfPrefab(existing.gameObject);
                changed |= RenameIfNeeded(existing.gameObject, "Rune Equipment Window");
                if (existing.transform.parent != fieldHudTransform)
                {
                    Undo.SetTransformParent(existing.transform, fieldHudTransform, "Move Rune Equipment Window to Field HUD");
                    changed = true;
                }
            }

            if (existing != null)
            {
                changed |= EnsureLastSibling(existing.transform, fieldHudTransform);
                changed |= AssignObject(so, "runeLoadout", existing);
            }
        }

        // 1-2. Skill Equipment Window (Field HUD 하위 Canvas 직속 생성) 및 구형/중복 업그레이드
        if (fieldHudTransform != null)
        {
            var allSkills = Object.FindObjectsByType<FieldSkillWindowUI>(FindObjectsInactive.Include);
            FieldSkillWindowUI existingSkill = null;
            for (int i = 0; i < allSkills.Length; i++)
            {
                var cand = allSkills[i];
                if (cand == null) continue;
                if (existingSkill == null && !NeedsSkillWindowUpgrade(cand.transform))
                {
                    existingSkill = cand;
                }
                else
                {
                    Undo.DestroyObjectImmediate(cand.gameObject);
                    changed = true;
                }
            }

            if (existingSkill == null)
            {
                existingSkill = DarkFantasyCanvasUIBuilder.BuildSkillEquipmentWindowInCanvas(fieldHudTransform, theme);
                if (existingSkill != null) changed = true;
            }
            else
            {
                changed |= UnpackIfPrefab(existingSkill.gameObject);
                changed |= RenameIfNeeded(existingSkill.gameObject, "Skill Equipment Window");
                if (existingSkill.transform.parent != fieldHudTransform)
                {
                    Undo.SetTransformParent(existingSkill.transform, fieldHudTransform, "Move Skill Equipment Window to Field HUD");
                    changed = true;
                }
            }

            if (existingSkill != null)
            {
                changed |= EnsureLastSibling(existingSkill.transform, fieldHudTransform);
                changed |= AssignObject(so, "skillWindow", existingSkill);
            }
        }

        // 2. Character Window (Character details / Character sheet / Shared Actions / Roster) 톤 통일
        if (charPanel != null)
        {
            changed |= UnifyFieldCharacterWindow(so, charPanel, theme);
            // 3. 미사용 구형 인라인 로드아웃 (Legacy Rune Card, FieldSkillLoadoutUI, Loadout Panel/Title) 실제 제거
            changed |= RemoveUnusedFieldObjects(so, charPanel);
        }

        // 4. Minimap / Party Popup / Rune Pickup Notice / FieldDialogueUI 톤 통일
        changed |= UnifyFieldHudAndDialogue(so, theme);

        // 4-2. 치유 석상 성소 플래시 & 축복 배너 (Field HUD 직속 생성)
        changed |= DarkFantasyCanvasUIBuilder.EnsureFieldHealingFeedbackInCanvas(so, fieldHudTransform, theme);

        // 4-3. North 뱀파이어 3마리 조우 설정
        foreach (var enemyCtrl in Object.FindObjectsByType<EnemyController>(FindObjectsInactive.Include))
        {
            if (enemyCtrl == null) continue;
            bool isNorth = enemyCtrl.gameObject.name.IndexOf("North", System.StringComparison.OrdinalIgnoreCase) >= 0;
            int desiredCount = isNorth ? 3 : 1;
            if (enemyCtrl.encounterCount != desiredCount)
            {
                var ecSo = new SerializedObject(enemyCtrl);
                ecSo.FindProperty("encounterCount").intValue = desiredCount;
                ecSo.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }
        }

        // 5. Field HUD 하이어라키 이름 및 순서 통일
        changed |= RenameAndOrderFieldCanvas(so, fieldHudTransform, searchScope);

        if (changed)
        {
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(mgr.gameObject.scene);
        }
    }

    private static bool UnifyFieldCharacterWindow(SerializedObject mgrSo, RectTransform charPanel, ThemeSprites theme)
    {
        bool changed = false;

        // Character window 배경 (Obsidian Dark Fantasy 톤)
        var rootImg = charPanel.GetComponent<Image>();
        if (rootImg != null)
        {
            if (theme.Backdrop != null && rootImg.sprite == null)
                changed |= SetSprite(rootImg, theme.Backdrop, Image.Type.Simple);
            changed |= SetColor(rootImg, new Color(0.65f, 0.65f, 0.72f, 1f));
        }

        // 직속/하위 패널 스타일링
        foreach (var img in charPanel.GetComponentsInChildren<Image>(true))
        {
            if (img == null || img == rootImg) continue;
            if (img.gameObject.GetComponentInParent<FieldRuneLoadoutUI>(true) != null) continue;
            if (img.gameObject.name == "Frame" || img.gameObject.name == "_FiligreeBorder") continue;
            if (img.GetComponent<Mask>() != null || img.GetComponent<RectMask2D>() != null || img.GetComponent<Scrollbar>() != null || img.GetComponent<Button>() != null) continue;

            string n = img.gameObject.name.ToLowerInvariant();
            if (n.Contains("viewport") || n.Contains("mask") || n.Contains("portrait") || n.Contains("icon") || n.Contains("glow") || n.Contains("highlight") || n.Contains("arrow"))
                continue;
            if (n.Contains("divider") || n.Contains("rule") || n == "line")
            {
                changed |= ApplyDivider(img, theme, GoldBorder);
                continue;
            }

            if (IsLegacyPanelSprite(img.sprite) || n.Contains("details") || n.Contains("sheet") || n.Contains("loadout") || n.Contains("panel") || n.Contains("surface"))
            {
                bool isMainCard = n.Contains("details") || n.Contains("sheet") || n.Contains("loadout") || n.Contains("panel");
                changed |= ApplyFiligreePanel(img.rectTransform, theme, isMainCard ? PanelFill : CardFill, isMainCard ? GoldBorder : SteelBorder);
            }
        }

        // 주요 버튼 스타일 통일 + RUNES / SKILLS를 스탯창에서 분리해 공용 버튼으로 배치
        var closeBtn = GetObj<Button>(mgrSo, "closeButton");
        var runeBtn = GetObj<Button>(mgrSo, "runeTab");
        var skillBtn = GetObj<Button>(mgrSo, "skillTab");
        var charNameTmp = GetObj<TMP_Text>(mgrSo, "characterName");
        var speedTmp = GetObj<TMP_Text>(mgrSo, "speed");

        changed |= ApplyFiligreeButton(closeBtn, theme, CardFill, GoldBorder, GoldBright);
        changed |= ApplyFiligreeButton(runeBtn, theme, CardFill, GoldBorder, GoldBright);
        changed |= ApplyFiligreeButton(skillBtn, theme, CardFill, GoldBorder, GoldBright);

        // 캐릭터 스탯 텍스트
        changed |= StyleText(charNameTmp, GoldBright);
        changed |= StyleText(GetObj<TMP_Text>(mgrSo, "hp"), TextPrimary);
        changed |= StyleText(GetObj<TMP_Text>(mgrSo, "attack"), TextPrimary);
        changed |= StyleText(GetObj<TMP_Text>(mgrSo, "defense"), TextPrimary);
        changed |= StyleText(speedTmp, TextPrimary);

        // 1) Character Sheet (전체 창 레이아웃 컨테이너)는 전체 화면 비율 복원,
        //    그 안의 Character Details (스탯 카드만) 우측 상단에 컴팩트하게 축소 (0.68..0.98, 0.48..0.90)
        var modelImg = GetObj<RawImage>(mgrSo, "modelImage");
        RectTransform sheetBox = null;
        RectTransform detailsBox = null;
        if (charNameTmp != null)
        {
            Transform cur = charNameTmp.transform.parent;
            while (cur != null && cur != charPanel)
            {
                bool hasStageOrClose = (modelImg != null && modelImg.transform.IsChildOf(cur))
                    || (closeBtn != null && closeBtn.transform.IsChildOf(cur));
                if (hasStageOrClose)
                {
                    if (sheetBox == null) sheetBox = cur as RectTransform;
                }
                else
                {
                    detailsBox = cur as RectTransform;
                }
                cur = cur.parent;
            }
        }

        if (sheetBox != null && sheetBox != charPanel)
        {
            if (SetAnchorsAndZeroOffsets(sheetBox, new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.94f)))
                changed = true;
            // 바깥 전체 박스의 사각 프레임/배경은 숨겨 룬·스킬 창과 동일한 오픈 다크 캔버스 톤 유지
            if (sheetBox.TryGetComponent<Image>(out Image sheetBg) && sheetBg.enabled)
            {
                sheetBg.enabled = false;
                changed = true;
            }
            Transform sheetFrame = sheetBox.Find("Frame");
            if (sheetFrame != null)
            {
                Undo.DestroyObjectImmediate(sheetFrame.gameObject);
                changed = true;
            }
        }
        if (detailsBox != null && detailsBox != charPanel && detailsBox != sheetBox)
        {
            // 상단 P CLOSE 버튼 및 헤더 구분선 아래로 내려 겹침 방지
            if (SetAnchorsAndZeroOffsets(detailsBox, new Vector2(0.65f, 0.44f), new Vector2(0.98f, 0.84f)))
                changed = true;
        }
        if (charNameTmp != null)
        {
            if (!charNameTmp.enableAutoSizing)
            {
                charNameTmp.enableAutoSizing = true;
                charNameTmp.fontSizeMin = 15f;
                charNameTmp.fontSizeMax = 28f;
                changed = true;
            }
            if (charNameTmp.overflowMode != TextOverflowModes.Overflow)
            {
                charNameTmp.overflowMode = TextOverflowModes.Overflow;
                changed = true;
            }
        }

        // 2) 공용 RUNES / SKILLS 버튼을 스탯창 아래 독립 공용 영역(Shared Actions)으로 분리
        changed |= DarkFantasyCanvasUIBuilder.EnsureCharacterStatAllocatorInCanvas(mgrSo, sheetBox != null ? sheetBox : charPanel, theme);
        if (runeBtn != null && skillBtn != null)
        {
            Transform actionsParent = sheetBox != null ? sheetBox : charPanel;
            Transform actionsTf = charPanel.Find("Shared Actions") ?? actionsParent.Find("Shared Actions");
            if (actionsTf == null)
            {
                var go = new GameObject("Shared Actions", typeof(RectTransform));
                go.transform.SetParent(actionsParent, false);
                actionsTf = go.transform;
                Undo.RegisterCreatedObjectUndo(go, "Create Shared Actions in Character Window");
                changed = true;
            }
            else if (actionsTf.parent != actionsParent)
            {
                Undo.SetTransformParent(actionsTf, actionsParent, "Move Shared Actions into Character Sheet");
                changed = true;
            }
            if (actionsTf is RectTransform actionsRt)
            {
                Vector2 minA = actionsParent == sheetBox ? new Vector2(0.65f, 0.08f) : new Vector2(0.64f, 0.13f);
                Vector2 maxA = actionsParent == sheetBox ? new Vector2(0.98f, 0.17f) : new Vector2(0.94f, 0.22f);
                if (SetAnchorsAndZeroOffsets(actionsRt, minA, maxA))
                    changed = true;
            }

            if (runeBtn.transform.parent != actionsTf)
            {
                Undo.SetTransformParent(runeBtn.transform, actionsTf, "Move Runes Button to Shared Actions");
                changed = true;
            }
            if (skillBtn.transform.parent != actionsTf)
            {
                Undo.SetTransformParent(skillBtn.transform, actionsTf, "Move Skills Button to Shared Actions");
                changed = true;
            }

            if (runeBtn.transform is RectTransform rRt && SetAnchorsAndZeroOffsets(rRt, new Vector2(0f, 0f), new Vector2(0.48f, 1f)))
                changed = true;
            if (skillBtn.transform is RectTransform sRt && SetAnchorsAndZeroOffsets(sRt, new Vector2(0.52f, 0f), new Vector2(1f, 1f)))
                changed = true;
        }

        // 스탯창 안 SPEED 행 아래 남는 구형 구분선 제거
        if (detailsBox != null && speedTmp != null)
        {
            float speedBottomY = speedTmp.rectTransform.position.y - 16f;
            var dividersToRemove = new List<GameObject>();
            foreach (var img in detailsBox.GetComponentsInChildren<Image>(true))
            {
                if (img == null || img.rectTransform == detailsBox || img.gameObject.name == "Frame") continue;
                string n = img.gameObject.name.ToLowerInvariant();
                if ((n.Contains("divider") || n.Contains("rule") || n == "line")
                    && img.rectTransform.position.y < speedBottomY)
                {
                    dividersToRemove.Add(img.gameObject);
                }
            }
            foreach (var go in dividersToRemove)
            {
                if (go == null) continue;
                Undo.DestroyObjectImmediate(go);
                changed = true;
            }
        }

        // 로스터 슬롯 -> 무대(Character Stage) 확장 (0.01..0.63, 0.13..0.88) + 하단 캐릭터 아래 이름바 배치
        if (modelImg != null)
        {
            modelImg.raycastTarget = true;
            RectTransform stageRt = modelImg.rectTransform;
            Transform stageHost = stageRt.parent;
            if (stageHost is RectTransform hostRt && hostRt != charPanel && hostRt != sheetBox && hostRt.gameObject.name.Contains("Stage"))
            {
                if (SetAnchorsAndZeroOffsets(hostRt, new Vector2(0.01f, 0.13f), new Vector2(0.63f, 0.88f)))
                    changed = true;
                if (SetAnchorsAndZeroOffsets(stageRt, Vector2.zero, Vector2.one))
                    changed = true;
            }
            else if (SetAnchorsAndZeroOffsets(stageRt, new Vector2(0.01f, 0.13f), new Vector2(0.63f, 0.88f)))
            {
                changed = true;
            }
        }

        var rosterProp = mgrSo.FindProperty("rosterSlots");
        if (rosterProp != null && rosterProp.isArray)
        {
            int count = rosterProp.arraySize;
            for (int i = 0; i < count; i++)
            {
                var el = rosterProp.GetArrayElementAtIndex(i);
                var btn = el.FindPropertyRelative("button")?.objectReferenceValue as Button;
                var port = el.FindPropertyRelative("portrait")?.objectReferenceValue as Image;
                var lbl = el.FindPropertyRelative("label")?.objectReferenceValue as TMP_Text;
                var hl = el.FindPropertyRelative("highlight")?.objectReferenceValue as Graphic;
                changed |= ApplyFiligreeButton(btn, theme, CardFill, i == 0 ? GoldBorder : SteelBorder, TextPrimary);
                changed |= StyleText(lbl, TextPrimary);
                if (hl != null) changed |= SetColor(hl, GoldBright);

                if (btn != null && btn.transform is RectTransform slotRt)
                {
                    if (slotRt.parent != null && slotRt.parent.TryGetComponent<LayoutGroup>(out LayoutGroup lg) && lg.enabled)
                    {
                        lg.enabled = false;
                        changed = true;
                    }
                    // 왼쪽 상단 "PARTY" 컨테이너에 묶여 있었다면 하단 무대 폭으로 확장
                    bool hasSubRosterBox = false;
                    if (slotRt.parent != null && slotRt.parent != charPanel && slotRt.parent.TryGetComponent<RectTransform>(out RectTransform rParent))
                    {
                        string pName = rParent.gameObject.name.ToLowerInvariant();
                        if (pName.Contains("roster") || pName.Contains("party") || pName.Contains("list"))
                        {
                            hasSubRosterBox = true;
                            if (SetAnchorsAndZeroOffsets(rParent, new Vector2(0.01f, 0.04f), new Vector2(0.66f, 0.13f)))
                                changed = true;
                        }
                    }

                    // 2명 기준 좌/우 캐릭터 바로 아래에 이름바 배치
                    float centerNorm = hasSubRosterBox
                        ? (count <= 1 ? 0.5f : Mathf.Lerp(0.32f, 0.68f, (float)i / Mathf.Max(1, count - 1)))
                        : (count <= 1 ? 0.355f : Mathf.Lerp(0.24f, 0.47f, (float)i / Mathf.Max(1, count - 1)));
                    float yAnchor = hasSubRosterBox ? 0.85f : 0.13f;
                    if (!Mathf.Approximately(slotRt.anchorMin.x, centerNorm) || !Mathf.Approximately(slotRt.anchorMin.y, yAnchor))
                    {
                        slotRt.anchorMin = new Vector2(centerNorm, yAnchor);
                        slotRt.anchorMax = new Vector2(centerNorm, yAnchor);
                        slotRt.pivot = new Vector2(0.5f, 1f);
                        slotRt.anchoredPosition = Vector2.zero;
                        slotRt.sizeDelta = new Vector2(180f, 44f);
                        changed = true;
                    }

                    // 하이라이트 바를 세로 막대에서 하단 골드 언더라인으로 변환
                    if (hl != null && hl.rectTransform != null && hl.gameObject != btn.gameObject && hl.gameObject.name != "Frame")
                    {
                        RectTransform hRt = hl.rectTransform;
                        if (!Mathf.Approximately(hRt.anchorMin.x, 0.08f) || !Mathf.Approximately(hRt.anchorMax.y, 0f))
                        {
                            hRt.anchorMin = new Vector2(0.08f, 0f);
                            hRt.anchorMax = new Vector2(0.92f, 0f);
                            hRt.pivot = new Vector2(0.5f, 0f);
                            hRt.anchoredPosition = new Vector2(0f, 3f);
                            hRt.sizeDelta = new Vector2(0f, 3f);
                            changed = true;
                        }
                    }

                    // 작은 이름바 안의 중복 초상화/프레임 잔여물 제거 + 중앙 정렬
                    if (port != null)
                    {
                        GameObject legacyPortGo = (port.transform.parent != null && port.transform.parent != btn.transform)
                            ? port.transform.parent.gameObject
                            : port.gameObject;
                        el.FindPropertyRelative("portrait").objectReferenceValue = null;
                        if (legacyPortGo != null && legacyPortGo != btn.gameObject)
                        {
                            Undo.DestroyObjectImmediate(legacyPortGo);
                            changed = true;
                        }
                    }
                    if (lbl != null)
                    {
                        if (lbl.alignment != TextAlignmentOptions.Center) { lbl.alignment = TextAlignmentOptions.Center; changed = true; }
                        if (SetAnchorsAndZeroOffsets(lbl.rectTransform, Vector2.zero, Vector2.one)) changed = true;
                    }
                }
            }
        }

        // Character details 내 기타 정적 텍스트 라벨(HP/ATK/DEF/SPD 등) 정리 + 기존 좌측 PARTY 라벨 제거
        var partyLabelsToDestroy = new List<GameObject>();
        foreach (var tmp in charPanel.GetComponentsInChildren<TMP_Text>(true))
        {
            if (tmp == null) continue;
            if (tmp.gameObject.GetComponentInParent<FieldRuneLoadoutUI>(true) != null) continue;
            if (tmp.gameObject.GetComponentInParent<FieldSkillWindowUI>(true) != null) continue;
            string t = (tmp.text ?? string.Empty).Trim().ToUpperInvariant();
            if (t == "PARTY")
            {
                partyLabelsToDestroy.Add(tmp.gameObject);
            }
            else if (t is "CHARACTER" or "CHARACTER DETAILS" or "CHARACTER SHEET" or "CHARACTER SKILLS" or "CHARACTER WINDOW")
                changed |= StyleText(tmp, GoldBright);
            else if (t is "HP" or "ATTACK" or "ATK" or "DEFENSE" or "DEF" or "SPEED" or "SPD" or "LV" or "LEVEL")
                changed |= StyleText(tmp, TextMuted);
        }
        foreach (var go in partyLabelsToDestroy)
        {
            if (go == null) continue;
            Undo.DestroyObjectImmediate(go);
            changed = true;
        }

        return changed;
    }

    private static bool RemoveUnusedFieldObjects(SerializedObject mgrSo, RectTransform charPanel)
    {
        if (charPanel == null) return false;
        bool changed = false;
        var runeBtn = GetObj<Button>(mgrSo, "runeTab");
        var skillBtn = GetObj<Button>(mgrSo, "skillTab");
        var hpTmp = GetObj<TMP_Text>(mgrSo, "hp");

        // 3. 미사용 구형 인라인 로드아웃 (Legacy Rune Card, Loadout Panel/Title 등) 정리
        var unused = new List<GameObject>();
        foreach (Transform tf in charPanel.GetComponentsInChildren<Transform>(true))
        {
            if (tf == null || tf == charPanel) continue;
            if (tf.GetComponentInParent<FieldRuneLoadoutUI>(true) != null) continue;
            if (tf.GetComponentInParent<FieldSkillWindowUI>(true) != null) continue;

            string low = tf.name.ToLowerInvariant();
            bool isButtonChild = (runeBtn != null && (tf == runeBtn.transform || runeBtn.transform.IsChildOf(tf)))
                || (skillBtn != null && (tf == skillBtn.transform || skillBtn.transform.IsChildOf(tf)));
            bool isDetails = hpTmp != null && hpTmp.transform.IsChildOf(tf);
            if (isButtonChild || isDetails) continue;

            if (low.StartsWith("legacy rune card") || low.StartsWith("rune card")
                || low == "loadout panel" || low == "loadout title" || low == "loadout"
                || low == "skill cards" || low == "_filigreeborder")
            {
                unused.Add(tf.gameObject);
            }
        }
        foreach (var go in unused)
        {
            if (go == null) continue;
            Undo.DestroyObjectImmediate(go);
            changed = true;
        }

        // 버튼 안의 구형 Highlight 이미지 (비활성 잔여물) 정리
        foreach (Button btn in new[] { runeBtn, skillBtn })
        {
            if (btn == null) continue;
            Transform hl = btn.transform.Find("Highlight") ?? btn.transform.Find("highlight");
            if (hl != null && hl.gameObject != btn.gameObject)
            {
                Undo.DestroyObjectImmediate(hl.gameObject);
                changed = true;
            }
        }
        return changed;
    }

    private static bool UnifyFieldHudAndDialogue(SerializedObject mgrSo, ThemeSprites theme)
    {
        bool changed = false;

        // Minimap 프레임 (Mask 컴포넌트가 없는 바깥 프레임에만 Filigree 적용)
        var mapImage = GetObj<RawImage>(mgrSo, "mapImage");
        if (mapImage != null)
        {
            Transform target = mapImage.transform.parent;
            if (target != null && (target.GetComponent<Mask>() != null || target.GetComponent<RectMask2D>() != null))
                target = target.parent;
            if (target is RectTransform mapFrame && mapFrame != null && mapFrame.GetComponent<Canvas>() == null)
                changed |= ApplyFiligreePanel(mapFrame, theme, ObsidianBackdrop, GoldBorder);
        }

        // Party Popup
        var partyPopup = GetObj<RectTransform>(mgrSo, "partyPopup");
        if (partyPopup != null)
        {
            changed |= ApplyFiligreePanel(partyPopup, theme, PanelFill, GoldBorder);
            changed |= StyleText(GetObj<TMP_Text>(mgrSo, "activeName"), GoldBright);
            var activePortrait = GetObj<Image>(mgrSo, "activePortrait");
            if (activePortrait != null && activePortrait.transform.parent is RectTransform pFrame && pFrame != partyPopup)
                changed |= EnsureFiligreeBorderChild(pFrame, theme, GoldBorder);
        }

        // Rune Pickup Notice
        var pickupNotice = GetObj<RectTransform>(mgrSo, "runePickupNotice");
        if (pickupNotice != null)
        {
            changed |= ApplyFiligreePanel(pickupNotice, theme, PanelFill, GoldBright);
            changed |= StyleText(GetObj<TMP_Text>(mgrSo, "runePickupTitle"), GoldBright);
        }

        // FieldDialogueUI
        var dialogue = GetObj<FieldDialogueUI>(mgrSo, "dialogue");
        if (dialogue != null)
        {
            var dSo = new SerializedObject(dialogue);
            var prompt = GetObj<RectTransform>(dSo, "prompt");
            if (prompt != null)
            {
                changed |= ApplyFiligreePanel(prompt, theme, PanelFill, GoldBorder);
                changed |= StyleKeyCapsInHierarchy(prompt, theme);
                changed |= StyleText(GetObj<TMP_Text>(dSo, "promptName"), TextPrimary);
            }

            var panel = GetObj<RectTransform>(dSo, "panel");
            if (panel != null)
            {
                changed |= ApplyFiligreePanel(panel, theme, ObsidianBackdrop, GoldBorder);
                foreach (var img in panel.GetComponentsInChildren<Image>(true))
                {
                    if (img == null || img.rectTransform == panel || img.gameObject.name == "Frame") continue;
                    string n = img.gameObject.name.ToLowerInvariant();
                    if (n.Contains("divider") || n.Contains("rule") || n == "line")
                        changed |= ApplyDivider(img, theme, GoldBorder);
                }
                changed |= StyleText(GetObj<TMP_Text>(dSo, "speaker"), GoldBright);
                changed |= StyleText(GetObj<TMP_Text>(dSo, "body"), TextPrimary);
                changed |= StyleText(GetObj<TMP_Text>(dSo, "progress"), TextMuted);
                changed |= ApplyFiligreeButton(GetObj<Button>(dSo, "nextButton"), theme, CardFill, GoldBorder, GoldBright);
                changed |= ApplyFiligreeButton(GetObj<Button>(dSo, "closeButton"), theme, CardFill, SteelBorder, TextPrimary);
            }
        }

        return changed;
    }

    // =========================================================================
    // Battle Scene
    // =========================================================================
    private static void SyncBattleScene(ThemeSprites theme)
    {
        var mgr = Object.FindAnyObjectByType<BattleUIManager>(FindObjectsInactive.Include);
        if (mgr == null) return;

        bool changed = false;
        var so = new SerializedObject(mgr);

        if (theme.InkBanner != null) changed |= AssignIfNull(so, "introBrushSprite", theme.InkBanner);
        if (theme.Divider != null) changed |= AssignIfNull(so, "introDividerSprite", theme.Divider);

        Canvas canvas = mgr.GetComponentInParent<Canvas>(true)?.rootCanvas
            ?? mgr.GetComponentInChildren<Canvas>(true)
            ?? Object.FindAnyObjectByType<Canvas>(FindObjectsInactive.Include);

        if (canvas != null)
        {
            Transform ct = canvas.transform;

            // 1. Battle Item Menu (Canvas 직속 생성/업그레이드)
            var existingItem = ct.GetComponentInChildren<BattleItemMenu>(true);
            if (existingItem != null && NeedsItemMenuUpgrade(existingItem.transform))
            {
                Undo.DestroyObjectImmediate(existingItem.gameObject);
                existingItem = null;
                changed = true;
            }
            if (existingItem == null)
            {
                existingItem = DarkFantasyCanvasUIBuilder.BuildBattleItemMenuInCanvas(ct, theme);
                if (existingItem != null) changed = true;
            }
            else
            {
                changed |= UnpackIfPrefab(existingItem.gameObject);
                changed |= RenameIfNeeded(existingItem.gameObject, "Battle Item Menu");
            }
            if (existingItem != null) changed |= AssignObject(so, "itemMenu", existingItem);

            // 2. Battle Victory Overlay (Canvas 직속 생성/업그레이드)
            var existingVictory = ct.GetComponentInChildren<BattleVictoryOverlay>(true);
            if (existingVictory != null && NeedsVictoryUpgrade(existingVictory.transform))
            {
                Undo.DestroyObjectImmediate(existingVictory.gameObject);
                existingVictory = null;
                changed = true;
            }
            if (existingVictory == null)
            {
                existingVictory = DarkFantasyCanvasUIBuilder.BuildBattleVictoryOverlayInCanvas(ct, theme);
                if (existingVictory != null) changed = true;
            }
            else
            {
                changed |= UnpackIfPrefab(existingVictory.gameObject);
                changed |= RenameIfNeeded(existingVictory.gameObject, "Battle Victory Overlay");
            }

            // 3. Free Aim Overlay (Canvas 직속 생성)
            var existingFreeAim = ct.GetComponentInChildren<BattleFreeAimUI>(true);
            if (existingFreeAim == null)
            {
                existingFreeAim = DarkFantasyCanvasUIBuilder.BuildFreeAimOverlayInCanvas(ct, theme);
                if (existingFreeAim != null) changed = true;
            }
            else
            {
                changed |= RenameIfNeeded(existingFreeAim.gameObject, "Free Aim Overlay");
            }
            if (existingFreeAim != null) changed |= AssignObject(so, "freeAimUI", existingFreeAim);

            // 3-2. 대상 선택 안내 UI (Canvas 직속 생성)
            changed |= DarkFantasyCanvasUIBuilder.EnsureTargetPromptInCanvas(so, ct, theme);

            // 4. 기존 BattleScene HUD / 패널들을 Dark Fantasy 톤으로 통일
            changed |= UnifyBattleCanvasUI(so, ct, theme);

            if (existingVictory != null)
            {
                changed |= EnsureLastSibling(existingVictory.transform, ct);
                changed |= AssignObject(so, "victoryOverlay", existingVictory);
            }
        }

        if (changed)
        {
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(mgr.gameObject.scene);
        }
    }

    private static bool UnifyBattleCanvasUI(SerializedObject mgrSo, Transform canvasTransform, ThemeSprites theme)
    {
        bool changed = false;

        // TurnPanel + 액션 버튼
        var turnPanel = GetObj<GameObject>(mgrSo, "TurnPanel");
        if (turnPanel != null)
        {
            var rt = turnPanel.GetComponent<RectTransform>();
            if (rt != null)
            {
                if (rt.Find("Frame") is RectTransform frameRt)
                    changed |= ApplyFrameAndMatte(frameRt, theme, ObsidianBackdrop, GoldBorder);
                else if (rt.GetComponent<Image>() != null)
                    changed |= ApplyFiligreePanel(rt, theme, ObsidianBackdrop, GoldBorder);
            }
            changed |= StyleDividerChildren(turnPanel.transform, theme, GoldBorder);
            changed |= StyleKeyCapsInHierarchy(turnPanel.transform, theme);
            changed |= StyleText(GetObj<TMP_Text>(mgrSo, "turnPhaseReadout"), GoldBright);
        }

        var attackBtn = GetObj<Button>(mgrSo, "btn_attack");
        var skillBtn = GetObj<Button>(mgrSo, "btn_skill");
        var itemBtn = GetObj<Button>(mgrSo, "btn_item");
        changed |= ApplyFiligreeButton(attackBtn, theme, CardFill, GoldBorder, TextPrimary);
        changed |= ApplyFiligreeButton(skillBtn, theme, CardFill, GoldBorder, TextPrimary);

        if (itemBtn == null && skillBtn != null && skillBtn.transform.parent != null)
        {
            Transform existingItemBtn = skillBtn.transform.parent.Find("Item Button");
            if (existingItemBtn != null)
            {
                itemBtn = existingItemBtn.GetComponent<Button>();
            }
            else
            {
                var clone = Object.Instantiate(skillBtn.gameObject, skillBtn.transform.parent);
                clone.name = "Item Button";
                Undo.RegisterCreatedObjectUndo(clone, "Create Item Button in Command Menu");
                itemBtn = clone.GetComponent<Button>();
                if (itemBtn != null) itemBtn.onClick.RemoveAllListeners();

                var skillRt = skillBtn.GetComponent<RectTransform>();
                var attackRt = attackBtn != null ? attackBtn.GetComponent<RectTransform>() : null;
                var itemRt = clone.GetComponent<RectTransform>();
                if (skillBtn.transform.parent.GetComponent<LayoutGroup>() == null && skillRt != null && itemRt != null)
                {
                    if (attackRt != null)
                    {
                        float leftX = Mathf.Min(attackRt.anchoredPosition.x, skillRt.anchoredPosition.x);
                        float gap = Mathf.Abs(skillRt.anchoredPosition.x - attackRt.anchoredPosition.x);
                        float step = gap >= 10f ? gap : Mathf.Max(skillRt.rect.width, 130f) + 12f;
                        itemRt.anchoredPosition = new Vector2(leftX - step, skillRt.anchoredPosition.y);
                    }
                    else
                    {
                        itemRt.anchoredPosition = skillRt.anchoredPosition + new Vector2(-160f, 0f);
                    }
                }

                var labels = clone.GetComponentsInChildren<TMP_Text>(true);
                if (labels.Length == 1)
                    labels[0].text = "[Q] ITEM";
                else
                {
                    for (int i = 0; i < labels.Length; i++)
                    {
                        string trimmed = labels[i].text != null ? labels[i].text.Trim() : string.Empty;
                        labels[i].text = trimmed.Length <= 2 ? "Q" : "ITEM";
                    }
                }
            }
            if (itemBtn != null) changed |= AssignObject(mgrSo, "btn_item", itemBtn);
        }

        changed |= ApplyFiligreeButton(itemBtn, theme, CardFill, GoldBorder, TextPrimary);
        changed |= ApplyFiligreeButton(GetObj<Button>(mgrSo, "btn_evasion"), theme, CardFill, SteelBorder, TextPrimary);
        changed |= ApplyFiligreeButton(GetObj<Button>(mgrSo, "btn_parrying"), theme, CardFill, GoldBorder, TextPrimary);

        // BattleSkillMenu (Skill Menu) — 속성 아이콘 & AP 다이아몬드 배지 포함 다크 판타지 통일
        var skillMenu = GetObj<BattleSkillMenu>(mgrSo, "skillMenu");
        if (skillMenu != null)
        {
            bool smChanged = false;
            var smSo = new SerializedObject(skillMenu);
            if (skillMenu.transform is RectTransform smRt)
                smChanged |= ApplyFiligreePanel(smRt, theme, ObsidianBackdrop, GoldBorder);
            smChanged |= StyleKeyCapsInHierarchy(skillMenu.transform, theme);
            smChanged |= StyleText(GetObj<TMP_Text>(smSo, "resource"), GoldBright);
            smChanged |= StyleText(GetObj<TMP_Text>(smSo, "pageNumber"), TextMuted);
            smChanged |= ApplyFiligreeButton(GetObj<Button>(smSo, "pageButton"), theme, CardFill, SteelBorder, TextPrimary);
            smChanged |= ApplyFiligreeButton(GetObj<Button>(smSo, "backButton"), theme, CardFill, GoldBorder, GoldBright);

            if (skillMenu.transform.Find("Heading")?.GetComponent<TMP_Text>() is TMP_Text headingTmp)
                smChanged |= StyleText(headingTmp, GoldBright);

            smChanged |= AssignIfNull(smSo, "meleeIconSprite", theme.SkillMelee);
            smChanged |= AssignIfNull(smSo, "bleedIconSprite", theme.SkillBleed);
            smChanged |= AssignIfNull(smSo, "flameBuffIconSprite", theme.SkillFlameBuff);
            smChanged |= AssignIfNull(smSo, "thunderThrustIconSprite", theme.SkillThunderThrust);
            smChanged |= AssignIfNull(smSo, "fireIconSprite", theme.SkillFire);
            smChanged |= AssignIfNull(smSo, "lightningIconSprite", theme.SkillLightning);
            smChanged |= AssignIfNull(smSo, "healIconSprite", theme.SkillHeal);
            smChanged |= AssignIfNull(smSo, "earthIconSprite", theme.SkillEarth);

            var slotsProp = smSo.FindProperty("slots");
            if (slotsProp != null && slotsProp.isArray)
            {
                for (int i = 0; i < slotsProp.arraySize; i++)
                {
                    var el = slotsProp.GetArrayElementAtIndex(i);
                    var btn = el.FindPropertyRelative("button")?.objectReferenceValue as Button;
                    var titleTmp = el.FindPropertyRelative("title")?.objectReferenceValue as TMP_Text;
                    var statsTmp = el.FindPropertyRelative("stats")?.objectReferenceValue as TMP_Text;
                    smChanged |= ApplyFiligreeButton(btn, theme, CardFill, GoldBorder, TextPrimary);
                    smChanged |= StyleText(titleTmp, TextPrimary);
                    smChanged |= StyleText(statsTmp, TextMuted);

                    if (btn != null)
                    {
                        Transform iconTf = btn.transform.Find("Icon");
                        if (iconTf == null)
                        {
                            var iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                            iconGo.transform.SetParent(btn.transform, false);
                            var irt = (RectTransform)iconGo.transform;
                            irt.anchorMin = new Vector2(0f, 0.5f);
                            irt.anchorMax = new Vector2(0f, 0.5f);
                            irt.pivot = new Vector2(0f, 0.5f);
                            irt.anchoredPosition = new Vector2(48f, 0f);
                            irt.sizeDelta = new Vector2(28f, 28f);
                            var iImg = iconGo.GetComponent<Image>();
                            iImg.preserveAspect = true;
                            iImg.raycastTarget = false;
                            Undo.RegisterCreatedObjectUndo(iconGo, "Add Skill Slot Icon");
                            iconTf = iconGo.transform;
                            smChanged = true;
                        }
                        if (iconTf.GetComponent<Image>() is Image slotIcon)
                            smChanged |= AssignObject(el.FindPropertyRelative("icon"), slotIcon);

                        Transform apTf = btn.transform.Find("AP Badge");
                        if (apTf == null)
                        {
                            var apGo = new GameObject("AP Badge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                            apGo.transform.SetParent(btn.transform, false);
                            var art = (RectTransform)apGo.transform;
                            art.anchorMin = new Vector2(1f, 1f);
                            art.anchorMax = new Vector2(1f, 1f);
                            art.pivot = new Vector2(0.5f, 0.5f);
                            art.anchoredPosition = new Vector2(-18f, -14f);
                            art.sizeDelta = new Vector2(32f, 32f);
                            var aImg = apGo.GetComponent<Image>();
                            if (theme.SkillApDiamond != null) aImg.sprite = theme.SkillApDiamond;
                            aImg.preserveAspect = true;
                            aImg.raycastTarget = false;

                            var costGo = new GameObject("Cost", typeof(RectTransform), typeof(TextMeshProUGUI));
                            costGo.transform.SetParent(apGo.transform, false);
                            var crt = (RectTransform)costGo.transform;
                            crt.anchorMin = Vector2.zero;
                            crt.anchorMax = Vector2.one;
                            crt.offsetMin = Vector2.zero;
                            crt.offsetMax = Vector2.zero;
                            var cTmp = costGo.GetComponent<TextMeshProUGUI>();
                            if (titleTmp != null) cTmp.font = titleTmp.font;
                            cTmp.fontSize = 14f;
                            cTmp.fontStyle = FontStyles.Bold;
                            cTmp.alignment = TextAlignmentOptions.Center;
                            cTmp.color = TextPrimary;
                            cTmp.text = "2";
                            cTmp.raycastTarget = false;

                            Undo.RegisterCreatedObjectUndo(apGo, "Add AP Diamond Badge");
                            apTf = apGo.transform;
                            smChanged = true;
                        }
                        else if (apTf.GetComponent<Image>() is Image apBg && theme.SkillApDiamond != null && apBg.sprite != theme.SkillApDiamond)
                        {
                            apBg.sprite = theme.SkillApDiamond;
                            smChanged = true;
                        }

                        smChanged |= AssignObject(el.FindPropertyRelative("apBadgeRoot"), apTf.gameObject);
                        if (apTf.Find("Cost")?.GetComponent<TMP_Text>() is TMP_Text costTmp)
                            smChanged |= AssignObject(el.FindPropertyRelative("apText"), costTmp);
                    }
                }
            }

            if (smChanged)
            {
                smSo.ApplyModifiedPropertiesWithoutUndo();
                changed = true;
            }
        }

        // PlayerStatusUI (Party Status 1..3) + Status Strip 연결
        var statusArrayProp = mgrSo.FindProperty("playerStatusUIs");
        if (statusArrayProp != null && statusArrayProp.isArray)
        {
            for (int i = 0; i < statusArrayProp.arraySize; i++)
            {
                if (statusArrayProp.GetArrayElementAtIndex(i).objectReferenceValue is PlayerStatusUI status && status != null)
                    changed |= UnifyPlayerStatusCard(status, theme);
            }
        }

        // Enemy Health HUD + Status Strip 연결
        var enemyRoot = GetObj<GameObject>(mgrSo, "enemyHealthPanel");
        if (enemyRoot != null)
        {
            var eName = GetObj<TMP_Text>(mgrSo, "enemyNameReadout");
            changed |= StyleText(eName, GoldBright);
            changed |= StyleText(GetObj<TMP_Text>(mgrSo, "enemyHpReadout"), TextPrimary);
            var track = enemyRoot.transform.Find("HP Bar/Ink Track") as RectTransform;
            if (track != null)
            {
                changed |= SetColor(track.GetComponent<Image>(), TrackFill);
                changed |= EnsureFiligreeBorderChild(track, theme, GoldBorder);
            }
            var fill = enemyRoot.transform.Find("HP Bar/Fill Lane/Crimson Fill")?.GetComponent<Image>();
            if (fill != null) changed |= SetColor(fill, CrimsonAccent);

            changed |= DarkFantasyCanvasUIBuilder.EnsureEnemyStatusBadgesInCanvas(
                mgrSo, enemyRoot.GetComponent<RectTransform>(), theme);
        }

        // Skill Timing Overlay (Timing Hint + Beat Labels)
        var skillTiming = GetObj<BattleSkillTimingUI>(mgrSo, "skillTiming");
        if (skillTiming != null)
        {
            var hintTf = FindAnyChild(skillTiming.transform, "Timing Hint", "Timing hint") as RectTransform;
            if (hintTf != null)
            {
                changed |= ApplyFiligreePanel(hintTf, theme, ObsidianBackdrop, GoldBorder);
                if (FindAnyChild(hintTf, "Hint label", "Hint Label")?.GetComponent<TMP_Text>() is TMP_Text hlTmp)
                {
                    changed |= StyleText(hlTmp, TextPrimary);
                    if (hlTmp.text != "SPACE")
                    {
                        hlTmp.text = "SPACE";
                        EditorUtility.SetDirty(hlTmp);
                        changed = true;
                    }
                    var stSo = new SerializedObject(skillTiming);
                    if (AssignObject(stSo, "instruction", hlTmp))
                    {
                        stSo.ApplyModifiedPropertiesWithoutUndo();
                        changed = true;
                    }
                }
            }
            foreach (var tmp in skillTiming.GetComponentsInChildren<TMP_Text>(true))
                changed |= StyleText(tmp, TextPrimary);
        }

        // Free Aim Overlay (하단 조작 힌트 바 다크 판타지 프레임)
        var freeAim = canvasTransform.GetComponentInChildren<BattleFreeAimUI>(true);
        if (freeAim != null)
        {
            if (freeAim.transform.Find("FreeAimHintBar") is RectTransform faBar)
                changed |= ApplyFiligreePanel(faBar, theme, ObsidianBackdrop, GoldBorder);
            foreach (var tmp in freeAim.GetComponentsInChildren<TMP_Text>(true))
            {
                if (tmp.gameObject.name == "ApReadout") changed |= StyleText(tmp, GoldBright);
                else changed |= StyleText(tmp, TextPrimary);
            }
        }

        // Battle Intro Overlay / Victory Fallback Overlay
        var introPanel = GetObj<GameObject>(mgrSo, "IntroPanel");
        if (introPanel != null)
            changed |= StyleText(GetObj<TMP_Text>(mgrSo, "monsterNameText"), TextPrimary);

        var victoryPanel = GetObj<GameObject>(mgrSo, "VictoryPanel");
        if (victoryPanel != null)
        {
            if (FindAnyChild(victoryPanel.transform, "Result Plaque/Frame", "Result plaque/Frame") is RectTransform vpFrame)
                changed |= ApplyFrameAndMatte(vpFrame, theme, ObsidianBackdrop, GoldBorder);
            changed |= StyleDividerChildren(victoryPanel.transform, theme, GoldBorder);
            changed |= StyleText(GetObj<TMP_Text>(mgrSo, "victoryRewardText"), TextPrimary);
            changed |= ApplyFiligreeButton(GetObj<Button>(mgrSo, "btn_resume"), theme, CardFill, GoldBorder, GoldBright);
        }

        // ActionTextPanel
        var actionPanel = GetObj<GameObject>(mgrSo, "actionNotificationPanel");
        if (actionPanel != null)
        {
            if (actionPanel.transform is RectTransform apRt && apRt.GetComponent<Image>() != null)
                changed |= ApplyFiligreePanel(apRt, theme, ObsidianBackdrop, GoldBorder);
            changed |= StyleDividerChildren(actionPanel.transform, theme, GoldBorder);
            changed |= StyleText(GetObj<TMP_Text>(mgrSo, "actionNotificationText"), GoldBright);
        }

        // DefeatPanel
        var defeatPanel = GetObj<GameObject>(mgrSo, "DefeatPanel");
        if (defeatPanel != null)
        {
            if (FindAnyChild(defeatPanel.transform, "Result Plaque/Frame", "Result plaque/Frame") is RectTransform rpFrame)
                changed |= ApplyFrameAndMatte(rpFrame, theme, ObsidianBackdrop, CrimsonAccent);
            changed |= StyleDividerChildren(defeatPanel.transform, theme, CrimsonAccent);
            if (FindAnyChild(defeatPanel.transform, "Txt_Defeat", "Defeat Title")?.GetComponent<TMP_Text>() is TMP_Text dt)
                changed |= StyleText(dt, CrimsonAccent);
            changed |= ApplyFiligreeButton(GetObj<Button>(mgrSo, "btn_home"), theme, CardFill, SteelBorder, TextPrimary);
            changed |= ApplyFiligreeButton(GetObj<Button>(mgrSo, "btn_retry"), theme, CardFill, GoldBorder, GoldBright);
        }

        // Turn Order 프레임
        Transform turnOrder = FindAnyChild(canvasTransform, "Battle HUD/Turn Order", "GamePanel/Turn Order");
        if (turnOrder != null)
        {
            for (int i = 0; i < turnOrder.childCount; i++)
            {
                if (turnOrder.GetChild(i) is not RectTransform card) continue;
                bool isCurrent = card.name == "Current Turn";
                changed |= ApplyFiligreePanel(card, theme, PanelFill, isCurrent ? GoldBright : SteelBorder);
            }
        }

        // 플로팅 데미지/회복 팝업 풀 (Battle HUD 직속 생성)
        Transform gamePanelTf = GetObj<GameObject>(mgrSo, "GamePanel")?.transform ?? canvasTransform;
        changed |= DarkFantasyCanvasUIBuilder.EnsureDamagePopupsInCanvas(mgrSo, gamePanelTf, theme);

        // BattleScene Canvas 하이어라키 이름 및 순서 통일
        changed |= RenameAndOrderBattleCanvas(mgrSo, canvasTransform);

        return changed;
    }

    private static bool UnifyPlayerStatusCard(PlayerStatusUI status, ThemeSprites theme)
    {
        bool changed = false;
        var stSo = new SerializedObject(status);
        Transform root = status.transform;

        if (root.Find("Frame") is RectTransform frameRt)
            changed |= ApplyFrameAndMatte(frameRt, theme, PanelFill, SteelBorder);
        else if (root is RectTransform rt && rt.GetComponent<Image>() != null)
            changed |= ApplyFiligreePanel(rt, theme, PanelFill, SteelBorder);

        if (FindAnyChild(root, "Portrait Matte", "Portrait matte") is RectTransform pMatte)
            changed |= EnsureFiligreeBorderChild(pMatte, theme, GoldBorder);

        if (FindAnyChild(root, "Party Accent", "Party accent")?.GetComponent<Image>() is Image accent)
            changed |= SetColor(accent, GoldBright);

        changed |= StyleDividerChildren(root, theme, GoldBorder);
        var nameTmp = GetObj<TMP_Text>(stSo, "txt_Name");
        changed |= StyleText(nameTmp, GoldBright);
        changed |= StyleText(GetObj<TMP_Text>(stSo, "hpValue"), TextPrimary);
        changed |= StyleText(GetObj<TMP_Text>(stSo, "apValue"), TextPrimary);

        changed |= StyleBar(FindAnyChild(root, "HP Bar", "hpBar"), theme, CrimsonAccent);
        changed |= StyleBar(FindAnyChild(root, "AP Bar", "apBar"), theme, ArcanaTeal);

        if (DarkFantasyCanvasUIBuilder.EnsureAllyStatusBadgesInCanvas(stSo, root as RectTransform, theme))
        {
            stSo.ApplyModifiedPropertiesWithoutUndo();
            changed = true;
        }
        return changed;
    }

    private static bool AssignObject(SerializedProperty prop, Object asset)
    {
        if (prop == null || prop.objectReferenceValue == asset) return false;
        prop.objectReferenceValue = asset;
        return true;
    }

    private static bool StyleBar(Transform bar, ThemeSprites theme, Color fillColor)
    {
        if (bar == null) return false;
        bool changed = false;
        if (bar.Find("BackGround")?.GetComponent<Image>() is Image bg)
            changed |= SetColor(bg, TrackFill);
        if (bar.Find("Fill Area/Fill")?.GetComponent<Image>() is Image fill)
            changed |= SetColor(fill, fillColor);
        if (bar.Find("Frame") is RectTransform frameRt)
        {
            if (theme.Border != null)
                changed |= SetSprite(frameRt.GetComponent<Image>(), theme.Border, Image.Type.Sliced);
            changed |= SetColor(frameRt.GetComponent<Image>(), SteelBorder);
        }
        return changed;
    }

    // =========================================================================
    // Helpers
    // =========================================================================
    private static bool NeedsRuneWindowUpgrade(Transform root)
    {
        if (root == null) return false;
        return root.Find("Header/Mode Tabs") == null
            || root.Find("Character Bar/Character Tabs") == null
            || root.Find("Character Bar/Stats") == null
            || root.Find("Rune List") == null
            || root.Find("Rune Slots/Footer") == null
            || root.Find("Footer") != null
            || root.Find("Stage") != null
            || root.Find("Body") != null
            || root.Find("LeftRuneList") != null;
    }

    private static bool NeedsSkillWindowUpgrade(Transform root)
    {
        if (root == null) return false;
        return root.Find("Header/Mode Tabs") == null
            || root.Find("Character Bar/Character Tabs") == null
            || root.Find("Character Bar/Stats") == null
            || root.Find("Skill Constellation/Tree Field") == null
            || root.Find("Skill Constellation/Title") == null
            || root.Find("Skill Constellation/Silhouette/Edge Fade") != null
            || root.Find("Skill Slots/Page Tabs") == null;
    }

    private static bool NeedsItemMenuUpgrade(Transform root)
    {
        if (root == null) return false;
        return root.Find("Panel/Entries") == null || root.Find("Panel/_FiligreeBorder") != null;
    }

    private static bool NeedsVictoryUpgrade(Transform root)
    {
        if (root == null) return false;
        return root.Find("Stats Box/Frame") == null
            || root.Find("StatsBox") != null
            || root.Find("StatsBox/_FiligreeBorder") != null;
    }

    private static Transform FindAnyChild(Transform root, params string[] paths)
    {
        if (root == null) return null;
        foreach (string p in paths)
        {
            Transform hit = root.Find(p);
            if (hit != null) return hit;
        }
        return null;
    }

    // =========================================================================
    // Unified Hierarchy Naming & Ordering
    // =========================================================================
    private static readonly Dictionary<string, string> FieldTitleCaseMap = new(StringComparer.OrdinalIgnoreCase)
    {
        { "Character window", "Character Window" },
        { "Character details", "Character Details" },
        { "Character sheet", "Character Sheet" },
        { "Character stage", "Character Stage" },
        { "Character preview", "Character Preview" },
        { "Character name", "Character Name" },
        { "Loadout", "Loadout Panel" },
        { "Loadout title", "Loadout Title" },
        { "Loadout divider", "Divider" },
        { "Skill cards", "Skill Cards" },
        { "Skill card template", "Skill Card Template" },
        { "Slot prompt", "Slot Prompt" },
        { "Unequip skill", "Unequip Button" },
        { "Rune pickup notice", "Rune Pickup Notice" },
        { "Dialogue prompt", "Dialogue Prompt" },
        { "Dialogue panel", "Dialogue Panel" },
        { "Dialogue divider", "Divider" },
        { "Dialogue surface", "Surface" },
        { "Dialogue text", "Dialogue Text" },
        { "Next dialogue", "Next Button" },
        { "Close dialogue", "Close Button" },
        { "Active character", "Active Character" },
        { "Panel surface", "Surface" },
    };

    private static bool RenameAndOrderFieldCanvas(SerializedObject mgrSo, Transform fieldHudTransform, Transform searchScope)
    {
        if (fieldHudTransform == null) return false;
        bool changed = false;

        var charPanel = GetObj<RectTransform>(mgrSo, "characterPanel");
        var partyPopup = GetObj<RectTransform>(mgrSo, "partyPopup");
        var pickupNotice = GetObj<RectTransform>(mgrSo, "runePickupNotice");
        var mapImage = GetObj<RawImage>(mgrSo, "mapImage");

        Transform minimapRoot = null;
        if (mapImage != null)
        {
            Transform t = mapImage.transform;
            while (t != null && t.parent != fieldHudTransform && t.parent != searchScope) t = t.parent;
            minimapRoot = t;
            if (minimapRoot != null) changed |= RenameIfNeeded(minimapRoot.gameObject, "Minimap Panel");
        }

        if (partyPopup != null) changed |= RenameIfNeeded(partyPopup.gameObject, "Party Popup");
        if (pickupNotice != null) changed |= RenameIfNeeded(pickupNotice.gameObject, "Rune Pickup Notice");

        Transform dialoguePrompt = null;
        Transform dialoguePanel = null;
        var dialogue = GetObj<FieldDialogueUI>(mgrSo, "dialogue");
        if (dialogue != null)
        {
            var dSo = new SerializedObject(dialogue);
            dialoguePrompt = GetObj<RectTransform>(dSo, "prompt");
            dialoguePanel = GetObj<RectTransform>(dSo, "panel");
            if (dialoguePrompt != null) changed |= RenameIfNeeded(dialoguePrompt.gameObject, "Dialogue Prompt");
            if (dialoguePanel != null) changed |= RenameIfNeeded(dialoguePanel.gameObject, "Dialogue Panel");
            if (GetObj<Button>(dSo, "nextButton") is Button nb) changed |= RenameIfNeeded(nb.gameObject, "Next Button");
            if (GetObj<Button>(dSo, "closeButton") is Button cb) changed |= RenameIfNeeded(cb.gameObject, "Close Button");
        }

        if (charPanel != null)
        {
            changed |= RenameIfNeeded(charPanel.gameObject, "Character Window");
            if (GetObj<Button>(mgrSo, "closeButton") is Button cBtn) changed |= RenameIfNeeded(cBtn.gameObject, "Close Button");
            if (GetObj<Button>(mgrSo, "runeTab") is Button rBtn) changed |= RenameIfNeeded(rBtn.gameObject, "Runes Tab");
            if (GetObj<Button>(mgrSo, "skillTab") is Button sBtn) changed |= RenameIfNeeded(sBtn.gameObject, "Skills Tab");

            var rosterProp = mgrSo.FindProperty("rosterSlots");
            if (rosterProp != null && rosterProp.isArray)
            {
                for (int i = 0; i < rosterProp.arraySize; i++)
                {
                    var btn = rosterProp.GetArrayElementAtIndex(i).FindPropertyRelative("button")?.objectReferenceValue as Button;
                    if (btn != null) changed |= RenameIfNeeded(btn.gameObject, $"Roster Slot {i + 1}");
                }
            }

            foreach (Transform tf in charPanel.GetComponentsInChildren<Transform>(true))
            {
                if (tf != null && FieldTitleCaseMap.TryGetValue(tf.gameObject.name, out string clean))
                    changed |= RenameIfNeeded(tf.gameObject, clean);
            }
        }

        // Field HUD 직계 형제 순서 정리 (성소 플래시 -> HUD -> 알림 -> 대화 -> 캐릭터 창 -> 룬 창 -> 스킬 창)
        var healingFlash = GetObj<Image>(mgrSo, "healingAuraFlash")?.transform;
        var healingNotice = GetObj<RectTransform>(mgrSo, "healingRestNotice");
        var runeWindow = fieldHudTransform.GetComponentInChildren<FieldRuneLoadoutUI>(true)?.transform;
        var skillWindowTf = fieldHudTransform.GetComponentInChildren<FieldSkillWindowUI>(true)?.transform;
        changed |= OrderCanvasSiblings(fieldHudTransform,
            healingFlash, minimapRoot, partyPopup, pickupNotice, healingNotice, dialoguePrompt, dialoguePanel, charPanel, runeWindow, skillWindowTf);

        return changed;
    }

    private static bool RenameAndOrderBattleCanvas(SerializedObject mgrSo, Transform canvasTransform)
    {
        if (canvasTransform == null) return false;
        bool changed = false;

        var gamePanel = GetObj<GameObject>(mgrSo, "GamePanel")?.transform;
        var actionPanel = GetObj<GameObject>(mgrSo, "actionNotificationPanel")?.transform;
        var turnPanel = GetObj<GameObject>(mgrSo, "TurnPanel")?.transform;
        var skillMenu = GetObj<BattleSkillMenu>(mgrSo, "skillMenu")?.transform;
        var skillTiming = GetObj<BattleSkillTimingUI>(mgrSo, "skillTiming")?.transform;
        var freeAimOverlay = canvasTransform.GetComponentInChildren<BattleFreeAimUI>(true)?.transform;
        var introPanel = GetObj<GameObject>(mgrSo, "IntroPanel")?.transform;
        var defeatPanel = GetObj<GameObject>(mgrSo, "DefeatPanel")?.transform;
        var victoryPanel = GetObj<GameObject>(mgrSo, "VictoryPanel")?.transform;
        var itemMenu = canvasTransform.GetComponentInChildren<BattleItemMenu>(true)?.transform;
        var victoryOverlay = canvasTransform.GetComponentInChildren<BattleVictoryOverlay>(true)?.transform;

        if (gamePanel != null)
        {
            changed |= RenameIfNeeded(gamePanel.gameObject, "Battle HUD");
            var enemyHud = GetObj<GameObject>(mgrSo, "enemyHealthPanel");
            if (enemyHud != null) changed |= RenameIfNeeded(enemyHud, "Enemy Health HUD");
        }

        var statusArray = mgrSo.FindProperty("playerStatusUIs");
        if (statusArray != null && statusArray.isArray)
        {
            for (int i = 0; i < statusArray.arraySize; i++)
            {
                if (statusArray.GetArrayElementAtIndex(i).objectReferenceValue is PlayerStatusUI st && st != null)
                {
                    changed |= RenameIfNeeded(st.gameObject, $"Party Status {i + 1}");
                    changed |= RenameChildIfFound(st.transform, "Portrait matte", "Portrait Matte");
                    changed |= RenameChildIfFound(st.transform, "Party accent", "Party Accent");
                    changed |= RenameChildIfFound(st.transform, "Rule", "Divider");
                    changed |= RenameChildIfFound(st.transform, "hpBar", "HP Bar");
                    changed |= RenameChildIfFound(st.transform, "apBar", "AP Bar");
                    changed |= RenameChildIfFound(st.transform, "name", "Name");
                }
            }
        }

        if (actionPanel != null)
        {
            changed |= RenameIfNeeded(actionPanel.gameObject, "Action Banner");
            changed |= RenameChildIfFound(actionPanel, "ActionText", "Action Text");
            changed |= RenameChildIfFound(actionPanel, "Rule", "Divider");
        }

        if (turnPanel != null)
        {
            changed |= RenameIfNeeded(turnPanel.gameObject, "Command Menu");
            changed |= RenameChildIfFound(turnPanel, "Command phase", "Command Phase");
            changed |= RenameChildIfFound(turnPanel, "Rule", "Divider");

            changed |= RenameActionButton(GetObj<Button>(mgrSo, "btn_attack"), "Attack Button");
            changed |= RenameActionButton(GetObj<Button>(mgrSo, "btn_skill"), "Skill Button");
            changed |= RenameActionButton(GetObj<Button>(mgrSo, "btn_parrying"), "Parry Button");
            changed |= RenameActionButton(GetObj<Button>(mgrSo, "btn_evasion"), "Evasion Button");
        }

        if (skillMenu != null)
        {
            changed |= RenameIfNeeded(skillMenu.gameObject, "Skill Menu");
            var smSo = new SerializedObject(skillMenu.GetComponent<BattleSkillMenu>());
            if (GetObj<TMP_Text>(smSo, "resource") is TMP_Text res) changed |= RenameIfNeeded(res.gameObject, "AP Value");
            if (GetObj<TMP_Text>(smSo, "pageNumber") is TMP_Text pg) changed |= RenameIfNeeded(pg.gameObject, "Page Number");
            if (GetObj<Button>(smSo, "pageButton") is Button pBtn) changed |= RenameIfNeeded(pBtn.gameObject, "Next Page Button");
            if (GetObj<Button>(smSo, "backButton") is Button bBtn) changed |= RenameIfNeeded(bBtn.gameObject, "Back Button");
        }

        if (skillTiming != null)
        {
            changed |= RenameIfNeeded(skillTiming.gameObject, "Skill Timing Overlay");
            changed |= RenameChildIfFound(skillTiming, "First timing", "First Timing");
            changed |= RenameChildIfFound(skillTiming, "Second timing", "Second Timing");
            changed |= RenameChildIfFound(skillTiming, "Timing hint", "Timing Hint");
        }

        if (introPanel != null)
        {
            changed |= RenameIfNeeded(introPanel.gameObject, "Battle Intro Overlay");
            if (GetObj<TMP_Text>(mgrSo, "monsterNameText") is TMP_Text mt) changed |= RenameIfNeeded(mt.gameObject, "Monster Title");
        }

        if (defeatPanel != null)
        {
            changed |= RenameIfNeeded(defeatPanel.gameObject, "Defeat Overlay");
            changed |= RenameChildIfFound(defeatPanel, "Result plaque", "Result Plaque");
            changed |= RenameChildIfFound(defeatPanel, "Txt_Defeat", "Defeat Title");
            if (GetObj<Button>(mgrSo, "btn_home") is Button hBtn) changed |= RenameIfNeeded(hBtn.gameObject, "Give Up Button");
            if (GetObj<Button>(mgrSo, "btn_retry") is Button rBtn) changed |= RenameIfNeeded(rBtn.gameObject, "Retry Button");
        }

        if (victoryPanel != null)
        {
            changed |= RenameIfNeeded(victoryPanel.gameObject, "Victory Fallback Overlay");
            changed |= RenameChildIfFound(victoryPanel, "Result plaque", "Result Plaque");
            if (GetObj<TMP_Text>(mgrSo, "victoryRewardText") is TMP_Text vr) changed |= RenameIfNeeded(vr.gameObject, "Reward Text");
            if (GetObj<Button>(mgrSo, "btn_resume") is Button rs) changed |= RenameIfNeeded(rs.gameObject, "Resume Button");
        }

        // Canvas 직계 형제 순서 정리
        var targetPrompt = GetObj<GameObject>(mgrSo, "targetPromptRoot")?.transform;
        changed |= OrderCanvasSiblings(canvasTransform,
            gamePanel, actionPanel, turnPanel, targetPrompt, skillMenu, skillTiming,
            freeAimOverlay, introPanel, defeatPanel, victoryPanel, itemMenu, victoryOverlay);

        return changed;
    }

    private static bool RenameActionButton(Button btn, string buttonName)
    {
        if (btn == null) return false;
        bool changed = RenameIfNeeded(btn.gameObject, buttonName);
        changed |= RenameChildIfFound(btn.transform, "Txt_Action", "Action Label");
        changed |= RenameChildIfFound(btn.transform, "Txt_PressedKey", "Key Label");
        changed |= RenameChildIfFound(btn.transform, "Rule", "Divider");
        return changed;
    }

    private static bool RenameChildIfFound(Transform parent, string oldName, string newName)
    {
        if (parent == null) return false;
        Transform child = parent.Find(oldName);
        return child != null && RenameIfNeeded(child.gameObject, newName);
    }

    private static bool OrderCanvasSiblings(Transform canvasTransform, params Transform[] ordered)
    {
        if (canvasTransform == null || ordered == null) return false;
        bool changed = false;
        int index = 0;
        foreach (Transform t in ordered)
        {
            if (t == null || t.parent != canvasTransform) continue;
            if (t.GetSiblingIndex() != index)
            {
                t.SetSiblingIndex(index);
                changed = true;
            }
            index++;
        }
        return changed;
    }

    private static bool IsLegacyPanelSprite(Sprite sprite)
    {
        if (sprite == null) return false;
        string name = sprite.name;
        return name.Contains("Panel") || name.Contains("Ink") || name.Contains("Brush")
            || name.Contains("Leather") || name.Contains("Folio") || name.Contains("Forged")
            || name.Contains("Button_UI") || name == "BackGround";
    }

    private static bool ApplyFrameAndMatte(RectTransform frameRt, ThemeSprites theme, Color fillColor, Color borderColor)
    {
        if (frameRt == null) return false;
        bool changed = false;
        Transform matteTf = frameRt.Find("Matte");
        if (matteTf != null && matteTf.GetComponent<Image>() is Image matteImg)
        {
            if (theme.Fill != null) changed |= SetSprite(matteImg, theme.Fill, Image.Type.Sliced);
            changed |= SetColor(matteImg, fillColor);
            if (frameRt.GetComponent<Image>() is Image frameImg && theme.Border != null)
            {
                changed |= SetSprite(frameImg, theme.Border, Image.Type.Sliced);
                changed |= SetColor(frameImg, borderColor);
                if (frameImg.raycastTarget) { frameImg.raycastTarget = false; changed = true; }
            }
            Transform nested = frameRt.Find("Frame");
            if (nested != null)
            {
                Undo.DestroyObjectImmediate(nested.gameObject);
                changed = true;
            }
            return changed;
        }
        return ApplyFiligreePanel(frameRt, theme, fillColor, borderColor);
    }

    private static bool ApplyFiligreePanel(RectTransform rt, ThemeSprites theme, Color fillColor, Color borderColor)
    {
        if (rt == null) return false;
        bool changed = false;
        var img = rt.GetComponent<Image>() ?? rt.gameObject.AddComponent<Image>();
        if (theme.Fill != null) changed |= SetSprite(img, theme.Fill, Image.Type.Sliced);
        changed |= SetColor(img, fillColor);
        changed |= EnsureFiligreeBorderChild(rt, theme, borderColor);
        return changed;
    }

    private static bool EnsureFiligreeBorderChild(RectTransform parent, ThemeSprites theme, Color borderColor)
    {
        if (parent == null || theme.Border == null) return false;
        bool changed = false;

        Transform legacy = parent.Find("_FiligreeBorder");
        if (legacy != null)
        {
            Undo.DestroyObjectImmediate(legacy.gameObject);
            changed = true;
        }

        Transform frameTf = parent.Find("Frame");
        if (frameTf == null)
        {
            var go = new GameObject("Frame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            go.transform.SetParent(parent, false);
            frameTf = go.transform;
            var frt = (RectTransform)frameTf;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            frameTf.SetAsLastSibling();
            Undo.RegisterCreatedObjectUndo(go, "Add Filigree Frame");
            changed = true;
        }

        var fImg = frameTf.GetComponent<Image>();
        if (fImg != null)
        {
            changed |= SetSprite(fImg, theme.Border, Image.Type.Sliced);
            changed |= SetColor(fImg, borderColor);
            if (fImg.raycastTarget) { fImg.raycastTarget = false; changed = true; }
        }
        return changed;
    }

    private static bool ApplyFiligreeButton(Button btn, ThemeSprites theme, Color fillColor, Color borderColor, Color textColor)
    {
        if (btn == null) return false;
        bool changed = false;
        changed |= ApplyFiligreePanel(btn.transform as RectTransform, theme, fillColor, borderColor);

        var cb = btn.colors;
        cb.normalColor = Color.white;
        cb.highlightedColor = new Color(1f, 0.96f, 0.86f, 1f);
        cb.pressedColor = new Color(0.80f, 0.75f, 0.64f, 1f);
        cb.selectedColor = cb.highlightedColor;
        cb.disabledColor = new Color(0.45f, 0.47f, 0.52f, 0.55f);
        if (btn.colors != cb) { btn.colors = cb; changed = true; }

        foreach (var tmp in btn.GetComponentsInChildren<TMP_Text>(true))
        {
            if (tmp == null) continue;
            string n = tmp.gameObject.name.ToLowerInvariant();
            if (n.Contains("key") || (tmp.text != null && tmp.text.Trim().Length <= 2))
                changed |= StyleText(tmp, GoldBright);
            else if (n.Contains("stat") || n.Contains("effect") || n.Contains("detail"))
                changed |= StyleText(tmp, TextMuted);
            else
                changed |= StyleText(tmp, textColor);
        }
        return changed;
    }

    private static bool StyleKeyCapsInHierarchy(Transform root, ThemeSprites theme)
    {
        if (root == null || theme.KeyCap == null) return false;
        bool changed = false;
        foreach (var img in root.GetComponentsInChildren<Image>(true))
        {
            if (img == null) continue;
            string n = img.gameObject.name.ToLowerInvariant();
            if (n == "key" || n == "keycap" || n.StartsWith("key"))
            {
                changed |= SetSprite(img, theme.KeyCap, Image.Type.Sliced);
                changed |= SetColor(img, CardFill);
            }
        }
        return changed;
    }

    private static bool StyleDividerChildren(Transform root, ThemeSprites theme, Color color)
    {
        if (root == null) return false;
        bool changed = false;
        foreach (var img in root.GetComponentsInChildren<Image>(true))
        {
            if (img == null) continue;
            string n = img.gameObject.name.ToLowerInvariant();
            if (n == "rule" || n.Contains("divider"))
                changed |= ApplyDivider(img, theme, color);
        }
        return changed;
    }

    private static bool ApplyDivider(Image img, ThemeSprites theme, Color color)
    {
        if (img == null || theme.Divider == null) return false;
        bool changed = false;
        changed |= SetSprite(img, theme.Divider, Image.Type.Simple);
        changed |= SetColor(img, color);
        if (img.raycastTarget) { img.raycastTarget = false; changed = true; }
        return changed;
    }

    private static bool SetSprite(Image img, Sprite sprite, Image.Type type)
    {
        if (img == null || sprite == null) return false;
        bool changed = false;
        if (img.sprite != sprite) { img.sprite = sprite; changed = true; }
        if (img.type != type) { img.type = type; changed = true; }
        return changed;
    }

    private static bool SetColor(Graphic g, Color c)
    {
        if (g == null || Approx(g.color, c)) return false;
        g.color = c;
        return true;
    }

    private static bool SetAnchorsAndZeroOffsets(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax)
    {
        if (rt == null) return false;
        bool approx = Mathf.Abs(rt.anchorMin.x - anchorMin.x) < 0.002f
            && Mathf.Abs(rt.anchorMin.y - anchorMin.y) < 0.002f
            && Mathf.Abs(rt.anchorMax.x - anchorMax.x) < 0.002f
            && Mathf.Abs(rt.anchorMax.y - anchorMax.y) < 0.002f
            && rt.offsetMin.sqrMagnitude < 0.5f
            && rt.offsetMax.sqrMagnitude < 0.5f;
        if (approx) return false;

        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        return true;
    }

    private static bool StyleText(TMP_Text tmp, Color c)
    {
        if (tmp == null || Approx(tmp.color, c)) return false;
        tmp.color = c;
        return true;
    }

    private static bool Approx(Color a, Color b) =>
        Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f
        && Mathf.Abs(a.b - b.b) < 0.01f && Mathf.Abs(a.a - b.a) < 0.01f;

    private static bool UnpackIfPrefab(GameObject go)
    {
        if (!PrefabUtility.IsPartOfPrefabInstance(go)) return false;
        GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(go);
        if (root == null) return false;
        PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        return true;
    }

    private static bool RenameIfNeeded(GameObject go, string targetName)
    {
        if (go == null || go.name == targetName) return false;
        go.name = targetName;
        return true;
    }

    private static bool EnsureLastSibling(Transform t, Transform parent)
    {
        if (t == null || parent == null || t.GetSiblingIndex() == parent.childCount - 1) return false;
        t.SetAsLastSibling();
        return true;
    }

    private static bool AssignIfNull(SerializedObject so, string propName, Object asset)
    {
        if (asset == null) return false;
        var p = so.FindProperty(propName);
        if (p != null && p.objectReferenceValue == null)
        {
            p.objectReferenceValue = asset;
            return true;
        }
        return false;
    }

    private static bool AssignObject(SerializedObject so, string propName, Object asset)
    {
        var p = so.FindProperty(propName);
        if (p == null || p.objectReferenceValue == asset) return false;
        p.objectReferenceValue = asset;
        return true;
    }

    private static T GetObj<T>(SerializedObject so, string propName) where T : Object =>
        so.FindProperty(propName)?.objectReferenceValue as T;
}

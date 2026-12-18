using System;
using System.Collections.Generic;
using FpsTraining.Loadout;
using FpsTraining.Match;

namespace FpsTraining.MatchUI
{
    /// <summary>
    /// Everything the match screens are allowed to know, as plain data
    /// plus callbacks. This assembly never references Runtime: no
    /// motor, no weapon controller, no scene object crosses the line,
    /// only these DTOs (built by MatchMode at 10 Hz or on a change,
    /// never per frame) and the core's own serializable types
    /// (MatchSettings, ScoreboardRow - already information-filtered in
    /// the model, so the UI cannot leak an enemy's gun by painting
    /// carelessly).
    ///
    /// uGUI, not IMGUI, measured in this project: with Active Input
    /// Handling set to the Input System package an exe's OnGUI gets no
    /// input events, so IMGUI buy buttons render and never click. One
    /// EventSystem for the whole game (HudAndPause builds it; this UI
    /// only adds one if it somehow wakes first), one canvas of its own
    /// above the training HUD, all art original - flat slate panels, a
    /// teal accent and text, nothing copied from any shipped game.
    /// </summary>
    public sealed class MatchUiCallbacks
    {
        public Action<MatchSettings> StartMatch;
        public Action CloseSetup;
        public Action<MatchSettings> SavePreset;
        /// <summary>One shop click: Runtime buys or refunds by the
        /// offer's own status, so the button can never disagree with
        /// the shop logic about what a click means.</summary>
        public Action<string> BuyOrRefund;
        /// <summary>b19: clicking a requesting team-mate's card
        /// buys/refunds itemId FOR that team-mate with the human's
        /// credits. Only ever raised from the buy panel, never from
        /// gameplay input, so it cannot touch ADS.</summary>
        public Action<string, int> BuyForTeammate;
        /// <summary>b19: shop right-click always asks team-mates to
        /// buy itemId for the human (Shift makes no difference).</summary>
        public Action<string> RequestWeapon;
        public Action CloseBuy;
        /// <summary>Debug panel verbs, by stable name: plant-a, plant-b,
        /// defuse, detonate, carrier-died, win-alpha, win-bravo,
        /// credits, halftime, overtime, end-phase, fast-match,
        /// teleport-enemy, force-fight, kill-self, close.</summary>
        public Action<string> Debug;
        public Action RestartMatch;
        public Action ExitToMenu;
    }

    /// <summary>The config assets' defaults, so the setup screen can
    /// show a real number where a MatchSettings override says -1.</summary>
    public sealed class MatchSetupDefaults
    {
        public float BuySeconds = 30f;
        public float FirstBuySeconds = 45f;
        public float RoundSeconds = 100f;
        public int StartingCredits = 800;
        public int StandardRoundsToWin = 13;
        public int StandardRoundsPerHalf = 12;
        public int ShortRoundsToWin = 7;
        public int ShortRoundsPerHalf = 6;
        /// <summary>Last finished match, read back from disk, or empty.</summary>
        public string LastMatchLine = "";
        public MatchSettings SavedPreset;
    }

    public sealed class MatchFeedLine
    {
        public string Text = "";
        public bool InvolvesHuman;
        public bool HumanDied;
    }

    public sealed class MatchHudData
    {
        public int ScoreAlpha;
        public int ScoreBravo;
        public string Clock = "";
        public string PhaseLine = "";
        public int AliveAlpha;
        public int AliveBravo;
        public int TeamSize = 5;
        public int Health;
        public int Armor;
        public string ArmorName = "";
        public int Credits;
        public string WeaponName = "";
        public string AmmoLine = "";
        public string LoadoutLine = "";
        public string DeviceLine = "";
        public string Banner = "";
        public string SubBanner = "";
        public string Prompt = "";
        public string SpectateLine = "";
        public float MinimapX = 0.5f;
        public float MinimapY = 0.5f;
        public bool ClockUrgent;
        // Stage 3 device: channel bar (checkpoint -1 = none), minimap
        // marker already visibility-filtered by Runtime, kill radii as
        // fractions of map width.
        public bool ChannelVisible;
        public float ChannelFraction;
        public string ChannelLabel = "";
        public float ChannelCheckpoint = -1f;
        public bool SpikeMapVisible;
        public float SpikeMapX, SpikeMapY;
        public bool SpikeKillRadius;
        public float SpikeCoreMapRadius, SpikeOuterMapRadius;
        public bool SpikeCarrier, SpikeEquipped;
        public readonly List<MatchFeedLine> Feed = new List<MatchFeedLine>();
    }

    public sealed class BuyItemData
    {
        public string ItemId = "";
        public string DisplayName = "";
        public BuyCategory Category;
        public int Price;
        public BuyStatus Status;
        public string StatusLine = "";
        public string Detail = "";
        public string Shortcut = "";
        public bool Clickable;
    }

    public sealed class BuyTeammateData
    {
        public int PlayerId = -1;
        public string DisplayName = "";
        public int Credits;
        public string WeaponName = "";
        public bool NeedsPrimary;
        /// <summary>b19: this bot is asking the human for RequestItemId;
        /// the card highlights and clicking it buys that item.</summary>
        public bool HasHumanRequest;
        public string RequestItemId = "";
        /// <summary>Item the human already bought this mate and can
        /// refund by clicking the card again; empty when none.</summary>
        public string RefundableItemId = "";
        public string StatusLine = "";
    }

    public sealed class MatchBuyData
    {
        public int Credits;
        public bool UnlimitedCredits;
        public bool InBuyZone = true;
        public string ClockLine = "";
        /// <summary>The planning formula and the true floor, labelled
        /// as what they are - never a bare "minimum" (rules check:
        /// a survivor's flat 1000 can sit under the streak formula).</summary>
        public string MinNextLine = "";
        public string TeamLine = "";
        public string IncomeText = "";
        public string Note = "";
        /// <summary>Localized gift-buy strings, supplied by Runtime
        /// (this assembly cannot reference Stage5 localization).</summary>
        public string GiftHint = "";
        public string GiftSelectLabel = "";
        public readonly List<BuyItemData> Items = new List<BuyItemData>();
        public readonly List<BuyTeammateData> Teammates =
            new List<BuyTeammateData>();
    }

    public sealed class MatchScoreboardData
    {
        public string Title = "";
        public readonly List<ScoreboardRow> Rows = new List<ScoreboardRow>();
        public string HistoryText = "";
    }

    public sealed class MatchResultData
    {
        public string Title = "";
        public string Subtitle = "";
        public string Lines = "";
        public string IncomeText = "";
        public bool HumanWon;
    }
}

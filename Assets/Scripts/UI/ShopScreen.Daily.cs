using System;
using System.Linq;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Récompenses quotidiennes : un cadeau de connexion par jour (cycle de 7 jours qui ne se perd jamais) et 3 missions
    /// du jour accomplies en jouant. Onglet « QUOTIDIEN » de la boutique, et fenêtre à l'arrivée dans le hub.
    /// </summary>
    public partial class ShopScreen
    {
        static bool dailyPopupShown; // une fois par lancement du jeu, même si le joueur remet à plus tard

        void ShowMissions(RectTransform area, DateTime now)
        {
            UIKit.VLayout(area, 8);
            Header(area, Loc.T("CONNEXION QUOTIDIENNE"), Loc.T("Un cadeau chaque jour. Un jour manqué ne fait rien perdre."));
            var days = UIKit.Row(area, 150, 10);
            days.GetComponent<LayoutElement>().flexibleHeight = 0;
            LoginDays(days, now, () => { if (Profile.Data.ClaimLogin(DateTime.UtcNow)) Profile.Save(); });

            Header(area, Loc.T("MISSIONS DU JOUR"), Loc.F("{0} cristaux et {1} XP de saison par mission", ShopOffers.MissionCrystals, ShopOffers.MissionXp));
            var progress = Profile.Data.Missions(now);
            var missions = ShopOffers.Missions(now);
            for (int i = 0; i < missions.Count; i++) MissionRow(area, i, missions[i], progress, now);
        }

        static void Header(Transform parent, string title, string note)
        {
            var text = UISkin.Text(parent, $"<b>{title}</b>   <size={UIMetrics.TextMin}><color=#{UIKit.Hex(UISkin.TextDim)}>{note}</color></size>",
                28, UIKit.Gold, UISkin.FontBold);
            UIKit.Size(text, 34);
        }

        /// <summary>Les 7 jours du cycle de connexion ; claim : quand on touche le cadeau du jour.</summary>
        static void LoginDays(Transform row, DateTime now, Action claim)
        {
            var p = Profile.Data;
            bool canClaim = p.CanClaimLogin(now);
            int slot = p.LoginSlot(now);
            for (int i = 0; i < ShopOffers.Login.Length; i++)
            {
                var (crystals, xp) = ShopOffers.Login[i];
                bool done = i < slot || (i == slot && !canClaim);
                bool today = i == slot && canClaim;
                var tile = UIKit.Panel(row, today ? new Color(0.3f, 0.22f, 0.06f, 1f) : UIKit.CardColor, "Day");
                UIKit.Size(tile, -1, -1, 1);
                var v = UIKit.VLayout(tile, 2);
                v.padding = new RectOffset(6, 6, 6, 6);
                UIKit.Size(UISkin.Text(tile.transform, Loc.F("JOUR {0}", i + 1), 22, today ? UIKit.Gold : UISkin.TextDim, UISkin.FontBold,
                    TextAnchor.MiddleCenter), 26);
                var pic = UIKit.NewRect(tile.transform, "Reward");
                UIKit.Size(pic, -1, -1, 0).flexibleHeight = 1;
                Img(pic, ProceduralArt.Glow, crystals > 0 ? new Color(0.2f, 0.5f, 1f, 0.6f) : new Color(1f, 0.75f, 0.3f), new Vector2(0.15f, 0f), new Vector2(0.85f, 1f));
                if (crystals > 0) Img(pic, i == ShopOffers.Login.Length - 1 ? PackSprite(1) : CrystalSprite, Color.white, new Vector2(0.15f, 0.05f), new Vector2(0.85f, 0.95f));
                string label = crystals > 0 && xp > 0 ? $"{crystals}\n<size=18>+{xp} XP</size>" : crystals > 0 ? $"{crystals}" : $"{xp}\n<size=18>XP</size>";
                var amount = UISkin.Text(pic, label, 26, Color.white, UISkin.FontBold, TextAnchor.MiddleCenter);
                UIKit.Stretch(amount.rectTransform);
                amount.gameObject.AddComponent<Shadow>().effectColor = Color.black;
                UIKit.Size(UISkin.Text(tile.transform, Loc.T(done ? "REÇU" : today ? "TOUCHER" : crystals > 0 ? "CRISTAUX" : "PASS"), 20,
                    done ? UIKit.Good : today ? UISkin.TextWarm : UISkin.TextDim, UISkin.FontBold, TextAnchor.MiddleCenter), 24);
                if (done)
                {
                    var veil = UIKit.Panel(tile.transform, new Color(0, 0, 0, 0.5f), "Done");
                    veil.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                    UIKit.Stretch(veil.rectTransform);
                    Icon(tile.transform, "diplo_coche", UIKit.Good, new Vector2(0.5f, 0.5f), 52);
                }
                if (today)
                {
                    var halo = Icon(tile.transform, "diplo_halo", UIKit.Gold, new Vector2(0.5f, 0.5f), 190);
                    halo.transform.SetAsFirstSibling();
                    halo.gameObject.AddComponent<PassPulse>();
                    var b = tile.gameObject.AddComponent<Button>();
                    b.transition = Selectable.Transition.None;
                    b.onClick.AddListener(() => claim());
                }
            }
        }

        void MissionRow(Transform parent, int i, MissionDef m, DailyProgress progress, DateTime now)
        {
            int value = progress.progress[i];
            bool claimed = progress.claimed[i];
            bool ready = Profile.Data.CanClaimMission(i, now);
            var card = UIKit.Panel(parent, ready ? new Color(0.2f, 0.16f, 0.06f, 1f) : UIKit.CardColor, "Mission");
            UIKit.Size(card, 66);
            var h = UIKit.HLayout(card, 14);
            h.padding = new RectOffset(18, 10, 6, 6);

            var info = UIKit.NewRect(card.transform, "Info");
            UIKit.Size(info, -1, -1, 1);
            var text = UISkin.Text(info, m.Text, 26, UISkin.TextSteel, UISkin.FontBold);
            UIKit.Place(text.rectTransform, new Vector2(0, 1), new Vector2(0, 0), new Vector2(560, 32));
            var bar = UIKit.Panel(info, new Color(0, 0, 0, 0.5f), "Bar").rectTransform;
            bar.anchorMin = new Vector2(0, 0);
            bar.anchorMax = new Vector2(1, 0);
            bar.pivot = new Vector2(0, 0);
            bar.anchoredPosition = new Vector2(0, 4);
            bar.sizeDelta = new Vector2(0, 12);
            var fill = UIKit.Panel(bar, claimed || ready ? UIKit.Good : UIKit.Accent, "Fill").rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(Mathf.Clamp01(value / (float)m.Target), 1);
            fill.offsetMin = fill.offsetMax = Vector2.zero;

            UIKit.Size(UISkin.Text(card.transform, $"{value} / {m.Target}", 26, UISkin.TextWarm, UISkin.FontBold, TextAnchor.MiddleCenter), -1, 110);
            var reward = UISkin.Text(card.transform, $"+{ShopOffers.MissionCrystals}", 26, CrystalColor, UISkin.FontBold, TextAnchor.MiddleLeft);
            UIKit.Size(reward, -1, 70);
            AttachCrystal(reward, 30);
            UIKit.Size(UISkin.Text(card.transform, $"+{ShopOffers.MissionXp} XP", 24, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleCenter), -1, 110);
            Button b;
            if (claimed)
            {
                b = UISkin.Button(card.transform, Loc.T("REÇU"), null, fontSize: 24, wings: false);
                b.interactable = false;
            }
            else
            {
                b = UISkin.Button(card.transform, Loc.T("RÉCUPÉRER"), () =>
                {
                    if (Profile.Data.ClaimMission(i, DateTime.UtcNow)) Profile.Save();
                }, primary: ready, fontSize: 24, wings: false);
                b.interactable = ready;
            }
            UIKit.Size(b, -1, 210);
        }

        /// <summary>
        /// À l'arrivée dans le hub : le cadeau de connexion du jour, s'il n'a pas encore été pris (une fois par lancement).
        /// </summary>
        public static void DailyPopup(RectTransform hub)
        {
            var now = DateTime.UtcNow;
            if (dailyPopupShown || !Profile.Data.CanClaimLogin(now)) return;
            dailyPopupShown = true;

            var overlay = UIKit.Overlay(hub, new Color(0, 0, 0, 0.7f));
            var popup = overlay.gameObject;
            var panel = UISkin.Panel(overlay.transform);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180, 480));
            var v = UIKit.VLayout(panel, 12);
            v.padding = new RectOffset(50, 50, 30, 30);
            UIKit.Size(UISkin.Text(panel.transform, Loc.T("RÉCOMPENSE DU JOUR"), 40, StoneText, UISkin.FontTitle, TextAnchor.MiddleCenter), 52);
            var note = UISkin.Text(panel.transform, Loc.T("Revenez chaque jour : le 7e jour, un grand cadeau vous attend."),
                UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter);
            UIKit.Size(note, 30);
            var days = UIKit.Row(panel.transform, 170, 10);
            days.GetComponent<LayoutElement>().flexibleHeight = 0;
            var buttons = UIKit.Row(panel.transform, UIMetrics.MinTouch, UIMetrics.TouchGap);
            buttons.GetComponent<LayoutElement>().flexibleHeight = 0;

            void Claim()
            {
                var at = DateTime.UtcNow;
                var (crystals, xp) = ShopOffers.Login[Profile.Data.LoginSlot(at)];
                if (!Profile.Data.ClaimLogin(at)) return;
                Profile.Save();
                UIKit.Clear(days);
                LoginDays(days, at, () => { });
                note.text = $"<color=#{UIKit.Hex(UIKit.Good)}>" + (crystals > 0 && xp > 0 ? Loc.F("+{0} cristaux et +{1} XP de saison !", crystals, xp)
                    : crystals > 0 ? Loc.F("+{0} cristaux !", crystals) : Loc.F("+{0} XP de saison !", xp)) + "</color>";
                UIKit.Clear(buttons);
                UIKit.Size(UISkin.Button(buttons, Loc.T("SUPER !"), () => Destroy(popup), primary: true, fontSize: UIMetrics.TextButton, wings: false), -1, -1, 1);
            }

            LoginDays(days, now, Claim);
            UIKit.Size(UISkin.Button(buttons, Loc.T("RÉCUPÉRER"), Claim, primary: true, fontSize: UIMetrics.TextButton, wings: false), -1, -1, 1);
            UIKit.Size(UISkin.Button(buttons, Loc.T("PLUS TARD"), () => Destroy(popup), fontSize: UIMetrics.TextButton, wings: false), -1, 300);
        }
    }
}

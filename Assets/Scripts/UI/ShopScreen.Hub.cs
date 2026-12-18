using System;
using System.Linq;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Vitrine de la boutique dans le hub, à droite : solde, trois cartes (pass de saison, offre spéciale, récompenses du
    /// jour) avec une pastille quand quelque chose attend le joueur, puis les offres du jour.
    /// </summary>
    public partial class ShopScreen
    {
        public static void HubPanel(RectTransform hub, GameApp app)
        {
            var frame = UISkin.Panel(hub, "Shop");
            frame.color = new Color(1f, 1f, 1f, 0.85f); // la planète du hub reste visible derrière
            var panel = frame.rectTransform;
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.one;
            // Entre le menu (à gauche), le badge du compte (en haut) et le numéro de version (en bas).
            panel.offsetMin = new Vector2(680, 60);
            panel.offsetMax = new Vector2(-30, -176);
            var shop = panel.gameObject.AddComponent<ShopScreen>();
            shop.app = app;
            shop.compact = true;
            shop.screen = hub;
            shop.content = UIKit.Stretch(UIKit.NewRect(panel, "Content"), 18, 16, 18, 14);
            shop.Subscribe();
            DailyPopup(hub);
        }

        void BuildHub(RectTransform area, DateTime now)
        {
            UIKit.VLayout(area, 10);

            var head = UIKit.Row(area, 60, 12);
            head.GetComponent<LayoutElement>().flexibleHeight = 0;
            UIKit.Size(UISkin.Text(head, Loc.T("BOUTIQUE"), 32, StoneText, UISkin.FontTitle), -1, -1, 1);
            balance = UISkin.Text(head, "", 26, CrystalColor, UISkin.FontBold, TextAnchor.MiddleRight);
            UIKit.Size(balance, -1, 170);
            ShowBalance(balance, 36);
            UIKit.Size(UISkin.Button(head, Loc.T("TOUT VOIR"), () => app.ShowShop(Tab.Offers), fontSize: 22, wings: false), -1, 150);
            UIKit.Size(UISkin.Button(head, Loc.T("+ CRISTAUX"), () => app.ShowShop(Tab.Crystals), primary: true, fontSize: 22, wings: false), -1, 170);

            var features = UIKit.Row(area, 150, 12);
            features.GetComponent<LayoutElement>().flexibleHeight = 0;
            PassFeature(features, now);
            SpecialFeature(features, now);
            DailyFeature(features, now);

            var offersHead = UIKit.Row(area, 30, 10);
            offersHead.GetComponent<LayoutElement>().flexibleHeight = 0;
            UIKit.Size(UISkin.Text(offersHead, Loc.T("OFFRES DU JOUR"), 24, UISkin.TextWarm, UISkin.FontBold), -1, -1, 1);
            countdown = UISkin.Text(offersHead, "", 22, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleRight);
            UIKit.Size(countdown, -1, 260);

            var offers = UIKit.NewRect(area, "Offers");
            offers.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            UIKit.HLayout(offers, 10);
            foreach (var d in Cosmetics.Offers(now)) OfferCard(offers, d, small: true);
        }

        void HubCountdown(DateTime now)
        {
            if (countdown != null) countdown.text = Loc.F("Change dans {0:hh\\:mm\\:ss}", Cosmetics.NextRotation(now) - now);
        }

        /// <summary>Carte de la vitrine : un cadre coloré qu'on touche ; badge : nombre de choses à récupérer.</summary>
        RectTransform Feature(Transform parent, Color accent, string title, int badge, Action open)
        {
            var frame = UIKit.Panel(parent, new Color(accent.r, accent.g, accent.b, 0.85f), "Feature");
            UIKit.Size(frame, -1, -1, 1);
            var inner = UIKit.Panel(frame.transform, new Color(0.04f, 0.05f, 0.1f, 0.97f), "Inner").rectTransform;
            UIKit.Stretch(inner, 3, 3, 3, 3);
            var v = UIKit.VLayout(inner, 4);
            v.padding = new RectOffset(10, 10, 8, 8);
            var label = UISkin.Text(inner, title, 20, accent, UISkin.FontBold, TextAnchor.MiddleCenter);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 14;
            label.resizeTextMaxSize = 20;
            UIKit.Size(label, 24);
            var button = frame.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.ColorTint;
            button.onClick.AddListener(() => open());
            if (badge > 0)
            {
                var halo = Icon(frame.transform, "diplo_halo", accent, new Vector2(0.5f, 0.5f), 260);
                halo.transform.SetAsFirstSibling();
                halo.gameObject.AddComponent<PassPulse>();
                var dot = UIKit.Panel(frame.transform, Ribbon, "Badge");
                dot.raycastTarget = false;
                UIKit.Place(dot.rectTransform, new Vector2(1, 1), new Vector2(8, 8), new Vector2(40, 40));
                var n = UISkin.Text(dot.transform, badge.ToString(), 24, Color.white, UISkin.FontBold, TextAnchor.MiddleCenter);
                UIKit.Stretch(n.rectTransform);
            }
            return inner;
        }

        static Text Line(Transform parent, string text, int size, Color color, float height)
        {
            var t = UISkin.Text(parent, text, size, color, UISkin.FontBold, TextAnchor.MiddleCenter);
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 14;
            t.resizeTextMaxSize = size;
            UIKit.Size(t, height);
            return t;
        }

        void PassFeature(Transform parent, DateTime now)
        {
            var season = PassSeason(now);
            int claimable = Profile.Data.Claimable(season);
            var inner = Feature(parent, season?.Primary ?? UIKit.Gold, Loc.T("PASS DE SAISON"), claimable, () => app.ShowShop(Tab.Pass));
            if (season == null)
            {
                Line(inner, Loc.T("BIENTÔT"), 30, UISkin.TextSteel, 40);
                return;
            }
            int xp = Profile.Data.season.xp;
            Line(inner, Loc.F("PALIER {0}", Seasons.Level(xp)), 32, UISkin.TextWarm, 40);
            var bar = UIKit.Panel(inner, new Color(1, 1, 1, 0.1f), "Xp").rectTransform;
            UIKit.Size(bar, 10);
            var fill = UIKit.Panel(bar, season.Primary, "Fill").rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(Seasons.XpInLevel(xp) / (float)Seasons.TierXp, 1);
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            UIKit.Spacer(inner).GetComponent<LayoutElement>().flexibleHeight = 1;
            Line(inner, claimable > 0 ? Loc.F("{0} à récupérer !", claimable)
                : Loc.F("« {0} » • {1} j", season.Name, (int)(season.End - now).TotalDays), 20,
                claimable > 0 ? UIKit.Gold : UISkin.TextDim, 26);
        }

        void SpecialFeature(Transform parent, DateTime now)
        {
            if (Profile.Data.WelcomeAvailable(now))
            {
                var welcome = Feature(parent, new Color(0.25f, 0.95f, 0.85f), Loc.T("PACK DE BIENVENUE"), 0, () => app.ShowShop(Tab.Crystals));
                if (Profile.Data.MarkWelcomeSeen(now)) Profile.SaveQuiet();
                Tag(welcome.parent, $"-{ShopOffers.WelcomeDiscount} %", Ribbon, new Vector2(1, 1), new Vector2(8, 8), 80);
                var row = UIKit.NewRect(welcome, "Items");
                UIKit.Size(row, -1, -1, 0).flexibleHeight = 1;
                UIKit.HLayout(row, 4);
                foreach (var d in ShopOffers.Welcome) UIKit.Size(Preview(row, d), -1, -1, 1);
                var end = Profile.Data.WelcomeEnds ?? now.AddHours(ShopOffers.WelcomeHours);
                Line(welcome, Loc.F("{0} cristaux • encore {1}", ShopOffers.WelcomeCrystals, Remaining(end - now)), 20, UIKit.Bad, 26);
                return;
            }
            var b = ShopOffers.WeeklyBundle(now);
            var inner = Feature(parent, UIKit.Gold, Loc.T("ENSEMBLE DE LA SEMAINE"), 0, () => app.ShowShop(Tab.Offers));
            Tag(inner.parent, $"-{ShopOffers.BundleDiscount * 100:0} %", Ribbon, new Vector2(1, 1), new Vector2(8, 8), 80);
            var items = UIKit.NewRect(inner, "Items");
            UIKit.Size(items, -1, -1, 0).flexibleHeight = 1;
            UIKit.HLayout(items, 4);
            foreach (var d in b.Items) UIKit.Size(Preview(items, d), -1, -1, 1);
            bool complete = b.Items.All(Profile.Data.Owns);
            Line(inner, complete ? Loc.T("Ensemble complet") : Loc.F("{0} • {1} cristaux", Loc.T(b.PaletteName), ShopOffers.BundlePrice(b, Profile.Data)),
                20, complete ? UIKit.Good : CrystalColor, 26);
        }

        void DailyFeature(Transform parent, DateTime now)
        {
            var p = Profile.Data;
            int claimable = p.DailyClaimable(now);
            var inner = Feature(parent, new Color(0.45f, 0.7f, 1f), Loc.T("QUOTIDIEN"), claimable, () => app.ShowShop(Tab.Missions));
            var progress = p.Missions(now);
            var missions = ShopOffers.Missions(now);
            int done = Enumerable.Range(0, missions.Count).Count(i => progress.progress[i] >= missions[i].Target);
            Line(inner, p.CanClaimLogin(now) ? Loc.T("CADEAU DU JOUR") : Loc.F("JOUR {0} / 7", p.LoginSlot(now) + 1), 28, UISkin.TextWarm, 40);
            Line(inner, Loc.F("Missions : {0} / {1}", done, missions.Count), 22, UISkin.TextSteel, 28);
            UIKit.Spacer(inner).GetComponent<LayoutElement>().flexibleHeight = 1;
            Line(inner, claimable > 0 ? Loc.F("{0} à récupérer !", claimable) : Loc.T("Revenez demain"), 20,
                claimable > 0 ? UIKit.Gold : UISkin.TextDim, 26);
        }
    }
}

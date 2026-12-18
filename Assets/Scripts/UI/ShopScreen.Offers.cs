using System;
using System.Linq;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Offres spéciales de la boutique : ensemble de la semaine (-30 %), pack de bienvenue (une fois, 72 h), premier pack de
    /// Cristaux doublé, et la fiche d'un cosmétique avec son aperçu en action.
    /// </summary>
    public partial class ShopScreen
    {
        // ---------------- Ensemble de la semaine ----------------

        void BundleCard(Transform parent, BundleDef b, DateTime now)
        {
            var card = UIKit.Panel(parent, new Color(0.16f, 0.1f, 0.05f, 0.95f), "Bundle");
            UIKit.Size(card, -1, 360);
            var v = UIKit.VLayout(card, 8);
            v.padding = new RectOffset(14, 14, 12, 14);
            UIKit.Size(UISkin.Text(card.transform, Loc.T("ENSEMBLE DE LA SEMAINE"), UIMetrics.TextMin, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleCenter), 30);
            Tag(card.transform, $"-{ShopOffers.BundleDiscount * 100:0} %", Ribbon, new Vector2(1, 1), new Vector2(-8, -8), 90);

            var row = UIKit.NewRect(card.transform, "Items");
            UIKit.Size(row, -1, -1, 0).flexibleHeight = 1;
            UIKit.HLayout(row, 8);
            foreach (var d in b.Items)
            {
                var item = d;
                var pic = Preview(row, item);
                UIKit.Size(pic, -1, -1, 1);
                var open = pic.gameObject.AddComponent<Button>();
                open.transition = Selectable.Transition.None;
                open.onClick.AddListener(() => ShowItem(item));
                if (Profile.Data.Owns(item)) Icon(pic, "diplo_coche", UIKit.Good, new Vector2(1, 1), 30, new Vector2(-4, -4));
            }
            var name = UISkin.Text(card.transform, b.Name, 28, UISkin.TextWarm, UISkin.FontTitle, TextAnchor.MiddleCenter);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 18;
            name.resizeTextMaxSize = 28;
            UIKit.Size(name, 40);
            int price = ShopOffers.BundlePrice(b, Profile.Data);
            bool complete = b.Items.All(Profile.Data.Owns);
            string detail = complete ? Loc.T("Vous avez tout l'ensemble.")
                : Loc.F("{0} objets assortis • au lieu de {1}", b.Items.Count(i => !Profile.Data.Owns(i)),
                    b.Items.Where(i => !Profile.Data.Owns(i)).Sum(i => i.Price));
            UIKit.Size(UISkin.Text(card.transform, detail, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 30);

            Button buy;
            if (complete)
            {
                buy = UISkin.Button(card.transform, Loc.T("POSSÉDÉ"), null, fontSize: 26, wings: false);
                buy.interactable = false;
            }
            else buy = PriceButton(card.transform, price, () => AskBuyBundle(b), 30);
            UIKit.Size(buy, 80);
            UIKit.Size(UISkin.Text(card.transform, Loc.F("Change dans {0}", Remaining(ShopOffers.NextBundleRotation(now) - now)),
                20, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 24);
        }

        void AskBuyBundle(BundleDef b)
        {
            int price = ShopOffers.BundlePrice(b, Profile.Data);
            if (Profile.Data.crystals < price)
            {
                MissingCrystals();
                return;
            }
            Confirm(Loc.F("Acheter l'« {0} » ({1}) pour {2} cristaux ? Tout est équipé aussitôt.", b.Name,
                string.Join(", ", b.Items.Where(i => !Profile.Data.Owns(i)).Select(i => i.Name)), price), () =>
            {
                if (Profile.Data.BuyBundle(b, DateTime.UtcNow)) Profile.Save();
            });
        }

        // ---------------- Fiche d'un cosmétique ----------------

        /// <summary>Le cosmétique en action, et de quoi l'obtenir ou l'équiper.</summary>
        void ShowItem(CosmeticDef d)
        {
            if (confirm != null) Destroy(confirm);
            var now = DateTime.UtcNow;
            var overlay = UIKit.Overlay(screen, new Color(0, 0, 0, 0.75f));
            confirm = overlay.gameObject;
            overlay.gameObject.AddComponent<Button>().onClick.AddListener(() => Destroy(confirm));
            var panel = UISkin.Panel(overlay.transform);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1120, 660));
            panel.gameObject.AddComponent<Button>().transition = Selectable.Transition.None; // un toucher dans la fiche ne la ferme pas
            var v = UIKit.VLayout(panel, 10);
            v.padding = new RectOffset(50, 50, 34, 34);

            UIKit.Size(UISkin.Text(panel.transform, d.Name, 40, Cosmetics.RarityColor(d.Rarity), UISkin.FontTitle, TextAnchor.MiddleCenter), 52);
            string kind = $"{Cosmetics.RarityName(d.Rarity)} • {Cosmetics.CategoryName(d.Category)}";
            if (d.Exclusive) kind += $" • <color=#{UIKit.Hex(UIKit.Gold)}>{ExclusiveLabel(d)}</color>";
            UIKit.Size(UISkin.Text(panel.transform, kind, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 30);

            var stage = CosmeticShowcase.Create(panel.transform, d);
            UIKit.Size(stage, -1, -1, 0).flexibleHeight = 1;

            var row = UIKit.Row(panel.transform, UIMetrics.MinTouch, UIMetrics.TouchGap);
            row.GetComponent<LayoutElement>().flexibleHeight = 0;
            var bundle = ShopOffers.WeeklyBundle(now);
            if (Profile.Data.Owns(d))
                UIKit.Size(EquipButton(row, d, d.Category, UIMetrics.TextMin + 4), -1, -1, 1);
            else if (Cosmetics.Offers(now).Contains(d))
                UIKit.Size(PriceButton(row, d.Price, () =>
                {
                    Destroy(confirm);
                    AskBuy(d);
                }, UIMetrics.TextMin + 4, Loc.T("ACHETER")), -1, -1, 1);
            else if (bundle.Items.Contains(d))
                UIKit.Size(PriceButton(row, ShopOffers.BundlePrice(bundle, Profile.Data), () =>
                {
                    Destroy(confirm);
                    AskBuyBundle(bundle);
                }, UIMetrics.TextMin + 4, Loc.T("L'ENSEMBLE")), -1, -1, 1);
            else if (d.Season > 0)
                UIKit.Size(UISkin.Button(row, Loc.T("VOIR LE PASS DE SAISON"), () =>
                {
                    Destroy(confirm);
                    if (compact) app.ShowShop(Tab.Pass);
                    else Show(Tab.Pass);
                }, primary: true, fontSize: UIMetrics.TextMin + 4, wings: false), -1, -1, 1);
            else if (d.Pack)
                UIKit.Size(UISkin.Text(row, Loc.T("Uniquement dans le pack de bienvenue."), UIMetrics.TextMin, UISkin.TextSteel,
                    UISkin.FontBold, TextAnchor.MiddleCenter), -1, -1, 1);
            else
                UIKit.Size(UISkin.Text(row, Loc.T("Pas en vente aujourd'hui : il reviendra dans les offres du jour."), UIMetrics.TextMin,
                    UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter), -1, -1, 1);
            UIKit.Size(UISkin.Button(row, Loc.T("FERMER"), () => Destroy(confirm), fontSize: UIMetrics.TextMin + 4, wings: false), -1, 240);
        }

        // ---------------- Cristaux et pack de bienvenue ----------------

        static readonly string[] PackTags = { null, "POPULAIRE", null, "MEILLEURE OFFRE" };

        void ShowCrystals(RectTransform area, DateTime now)
        {
            UIKit.VLayout(area, 10);
            var row = UIKit.NewRect(area, "Packs");
            row.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            UIKit.HLayout(row, 16);
            var store = CrystalStore.Instance;
            if (Profile.Data.WelcomeAvailable(now))
            {
                WelcomeCard(row, now, small: false);
                if (Profile.Data.MarkWelcomeSeen(now)) Profile.SaveQuiet();
            }
            bool doubled = Profile.Data.FirstPackDoubled;
            for (int i = 0; i < Cosmetics.Packs.Length; i++)
            {
                var pack = Cosmetics.Packs[i];
                var card = UIKit.Panel(row, UIKit.CardColor, "Pack");
                UIKit.Size(card, -1, -1, 1);
                var v = UIKit.VLayout(card, 8);
                v.padding = new RectOffset(14, 14, 40, 14);
                var pic = UIKit.Panel(card.transform, new Color(0, 0, 0, 0.35f), "Preview").rectTransform;
                UIKit.Size(pic, -1, -1, 0).flexibleHeight = 1;
                // Plus gros pack, plus de cristaux sur la roche, et un halo plus large derrière.
                float k = 0.7f + 0.1f * i;
                Img(pic, ProceduralArt.Glow, new Color(0.2f, 0.5f, 1f, 0.55f), new Vector2(0.5f - k / 2, 0.5f - k / 2), new Vector2(0.5f + k / 2, 0.5f + k / 2));
                Img(pic, PackSprite(i), Color.white, new Vector2(0.02f, 0.02f), new Vector2(0.98f, 0.98f));
                string amount = doubled
                    ? $"{pack.Crystals * 2}\n<size=22>{Loc.F("dont {0} offerts", pack.Crystals)}</size>"
                    : $"{pack.Crystals}\n<size=22>{Loc.T("CRISTAUX")}</size>";
                UIKit.Size(UISkin.Text(card.transform, amount, 38, CrystalColor, UISkin.FontBold, TextAnchor.MiddleCenter), 84);
                string price = store != null ? store.Price(pack) : null;
                var b = UISkin.Button(card.transform, price ?? "…", () => store.Buy(pack), primary: true, fontSize: 30, wings: false);
                b.interactable = price != null;
                UIKit.Size(b, 80);
                if (doubled) Tag(card.transform, Loc.T("1ER ACHAT x2"), Ribbon, new Vector2(0.5f, 1), new Vector2(0, -6), 200);
                else if (PackTags[i] != null) Tag(card.transform, Loc.T(PackTags[i]), new Color(0.2f, 0.45f, 0.9f), new Vector2(0.5f, 1), new Vector2(0, -6), 200);
            }
            string note = Loc.T(store != null && store.Ready ? "Paiement sécurisé par l'App Store." : "Connexion à l'App Store…");
            if (doubled) note = Loc.T("Votre premier pack de Cristaux est doublé !") + "   " + note;
            UIKit.Size(UISkin.Text(area, note, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 34);
        }

        /// <summary>Pack de bienvenue : Cristaux et 3 exclusifs, une seule fois, pendant 72 h.</summary>
        void WelcomeCard(Transform parent, DateTime now, bool small)
        {
            var card = UIKit.Panel(parent, new Color(0.05f, 0.16f, 0.17f, 0.97f), "Welcome");
            if (!small) UIKit.Size(card, -1, 400);
            else UIKit.Size(card, -1, -1, 1);
            var v = UIKit.VLayout(card, small ? 4 : 8);
            v.padding = small ? new RectOffset(10, 10, 8, 8) : new RectOffset(16, 16, 14, 14);
            UIKit.Size(UISkin.Text(card.transform, Loc.T("PACK DE BIENVENUE"), small ? 22 : 28, UIKit.Gold, UISkin.FontTitle, TextAnchor.MiddleCenter), small ? 28 : 36);
            Tag(card.transform, $"-{ShopOffers.WelcomeDiscount} %", Ribbon, new Vector2(1, 1), new Vector2(-6, small ? -4 : -8), small ? 80 : 100);

            var items = UIKit.NewRect(card.transform, "Items");
            UIKit.Size(items, -1, -1, 0).flexibleHeight = 1;
            UIKit.HLayout(items, 6);
            var crystals = UIKit.Panel(items, new Color(0, 0, 0, 0.35f), "Crystals").rectTransform;
            UIKit.Size(crystals, -1, -1, 1);
            Img(crystals, ProceduralArt.Glow, new Color(0.2f, 0.5f, 1f, 0.5f), new Vector2(0f, 0.1f), new Vector2(1f, 1f));
            Img(crystals, PackSprite(3), Color.white, new Vector2(0.05f, 0.2f), new Vector2(0.95f, 1f));
            var amount = UISkin.Text(crystals, $"{ShopOffers.WelcomeCrystals}", small ? 24 : 30, Color.white, UISkin.FontBold, TextAnchor.LowerCenter);
            UIKit.Stretch(amount.rectTransform, 0, 2, 0, 0);
            foreach (var d in ShopOffers.Welcome)
            {
                var item = d;
                var pic = Preview(items, item);
                UIKit.Size(pic, -1, -1, 1);
                if (small) continue;
                var open = pic.gameObject.AddComponent<Button>();
                open.transition = Selectable.Transition.None;
                open.onClick.AddListener(() => ShowItem(item));
            }
            if (!small)
            {
                UIKit.Size(UISkin.Text(card.transform, Loc.F("{0} cristaux + coque légendaire, traînée et titre exclusifs", ShopOffers.WelcomeCrystals),
                    20, UISkin.TextSteel, UISkin.FontBody, TextAnchor.MiddleCenter), 48);
                var store = CrystalStore.Instance;
                string price = store != null ? store.Price(ShopOffers.WelcomeProductId) : null;
                var buy = UISkin.Button(card.transform, price ?? "…", () => store.Buy(ShopOffers.WelcomeProductId), primary: true, fontSize: 30, wings: false);
                buy.interactable = price != null;
                UIKit.Size(buy, 80);
            }
            var end = Profile.Data.WelcomeEnds ?? now.AddHours(ShopOffers.WelcomeHours);
            UIKit.Size(UISkin.Text(card.transform, Loc.F("Offre unique • encore {0}", Remaining(end - now)), 20, UIKit.Bad, UISkin.FontBold,
                TextAnchor.MiddleCenter), 24);
        }

        static Image Icon(Transform parent, string sprite, Color color, Vector2 anchor, float size, Vector2? offset = null)
        {
            var img = UIKit.NewRect(parent, "Icon").gameObject.AddComponent<Image>();
            img.sprite = UISkin.Sprite(sprite);
            img.color = color;
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UIKit.Place(img.rectTransform, anchor, offset ?? Vector2.zero, new Vector2(size, size));
            return img;
        }
    }
}

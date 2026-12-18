using System;
using System.Linq;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Boutique : 4 ou 5 offres du jour (changent à minuit UTC), collection des cosmétiques possédés à équiper,
    /// et packs de Cristaux achetés en argent réel. Deux formes : écran complet à onglets, ou panneau compact
    /// des offres du jour posé dans le hub (HubPanel).
    /// </summary>
    public class ShopScreen : MonoBehaviour
    {
        public static readonly Color CrystalColor = new(0.55f, 0.9f, 1f);
        static readonly Color StoneText = new(0.78f, 0.74f, 0.67f);

        public enum Tab { Offers, Collection, Crystals, Races }

        static readonly (Tab tab, string label)[] Tabs =
        {
            (Tab.Offers, "OFFRES DU JOUR"), (Tab.Races, "PEUPLES"), (Tab.Collection, "COLLECTION"), (Tab.Crystals, "CRISTAUX"),
        };

        static readonly (CosmeticCategory category, string label)[] CollectionTabs =
        {
            (CosmeticCategory.Trail, "Traînées"), (CosmeticCategory.FleetTint, "Flottes"), (CosmeticCategory.Explosion, "Explosions"),
            (CosmeticCategory.Nebula, "Nébuleuses"), (CosmeticCategory.Title, "Titres"), (CosmeticCategory.ShipSkin, "Vaisseaux"),
            (CosmeticCategory.BuildingSkin, "Bâtiments"),
        };

        GameApp app;
        bool compact; // panneau du hub : offres du jour seulement
        RectTransform screen, tabsRow, content;
        Text balance, countdown;
        Tab tab;
        CosmeticCategory collectionCategory = CosmeticCategory.Trail;
        DateTime nextRotation;
        GameObject confirm;
        Action back;

        public static GameObject Create(RectTransform root, GameApp app, Tab tab, Action back = null)
        {
            var rt = UIKit.Stretch(UIKit.NewRect(root, "Shop"));
            var shop = rt.gameObject.AddComponent<ShopScreen>();
            shop.app = app;
            shop.tab = tab;
            shop.back = back;
            shop.Build(rt);
            return rt.gameObject;
        }

        /// <summary>Boutique du jour dans le hub, à droite : la sélection rare du jour (4 ou 5 cosmétiques), le solde et l'achat de Cristaux.</summary>
        public static void HubPanel(RectTransform hub, GameApp app)
        {
            var frame = UISkin.Panel(hub, "DailyShop");
            frame.color = new Color(1f, 1f, 1f, 0.8f); // la planète du hub reste visible derrière
            var panel = frame.rectTransform;
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.one;
            // Entre le menu (à gauche), les boutons du haut et le numéro de version (en bas).
            panel.offsetMin = new Vector2(680, 60);
            panel.offsetMax = new Vector2(-30, -246);
            var shop = panel.gameObject.AddComponent<ShopScreen>();
            shop.app = app;
            shop.compact = true;
            shop.screen = hub;

            var v = UIKit.VLayout(panel, 12);
            v.padding = new RectOffset(24, 24, 18, 18);
            var head = UIKit.Row(panel, 64, 16);
            head.GetComponent<LayoutElement>().flexibleHeight = 0; // sinon l'en-tête partage la place libre avec les offres
            shop.countdown = UISkin.Text(head, "", 26, StoneText, UISkin.FontTitle);
            UIKit.Size(shop.countdown, -1, -1, 1);
            shop.balance = UISkin.Text(head, "", 26, CrystalColor, UISkin.FontBold, TextAnchor.MiddleRight);
            UIKit.Size(shop.balance, -1, 150);
            UIKit.Size(UISkin.Button(head, Loc.T("+ CRISTAUX"), () => app.ShowShop(Tab.Crystals), primary: true, fontSize: 24, wings: false), -1, 210);
            shop.content = UIKit.NewRect(panel, "Offers");
            shop.content.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            shop.Subscribe();
        }

        void Build(RectTransform root)
        {
            screen = root;
            UIKit.Overlay(screen, new Color(0, 0, 0, 0.45f)).raycastTarget = false;
            var panel = UISkin.Panel(screen).rectTransform;
            UIKit.Place(panel, new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(1360, 650));

            var title = UISkin.Text(panel, Loc.T("BOUTIQUE"), 40, StoneText, UISkin.FontTitle, TextAnchor.MiddleCenter);
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(600, 56));
            balance = UISkin.Text(panel, "", 30, CrystalColor, UISkin.FontBold, TextAnchor.MiddleRight);
            UIKit.Place(balance.rectTransform, new Vector2(1, 1), new Vector2(-50, -26), new Vector2(380, 52));

            tabsRow = UIKit.NewRect(panel, "Tabs");
            UIKit.Place(tabsRow, new Vector2(0.5f, 1), new Vector2(0, -96), new Vector2(1260, 80));
            UIKit.HLayout(tabsRow, UIMetrics.TouchGap);

            content = UIKit.Stretch(UIKit.NewRect(panel, "Content"), 50, 30, 50, 196);

            var backButton = UISkin.Button(screen, Loc.T("RETOUR"), () => (this.back ?? app.ShowHub)(), fontSize: UIMetrics.TextButton);
            UIKit.Place((RectTransform)backButton.transform, new Vector2(0, 0), new Vector2(100, 30), new Vector2(240, UIMetrics.MinTouch));
            countdown = UISkin.Text(screen, "", UIMetrics.TextBody, UISkin.TextWarm, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Place(countdown.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 48), new Vector2(700, 60));
            Subscribe();
        }

        void Subscribe()
        {
            Profile.Changed += Rebuild;
            if (CrystalStore.Instance != null) CrystalStore.Instance.Changed += Rebuild;
            Rebuild();
        }

        void OnDestroy()
        {
            Profile.Changed -= Rebuild;
            if (CrystalStore.Instance != null) CrystalStore.Instance.Changed -= Rebuild;
        }

        void Update()
        {
            var now = DateTime.UtcNow;
            if (now >= nextRotation) { Rebuild(); return; }
            var left = nextRotation - now;
            countdown.text = compact
                ? Loc.T("BOUTIQUE DU JOUR") + $"\n<size={UIMetrics.TextMin}><color=#{UIKit.Hex(UISkin.TextWarm)}>" + Loc.F("Change dans {0:hh\\:mm\\:ss}", left) + "</color></size>"
                : Loc.F("Nouvelles offres dans {0:hh\\:mm\\:ss}", left);
        }

        void Show(Tab t)
        {
            tab = t;
            Rebuild();
        }

        void Rebuild()
        {
            var now = DateTime.UtcNow;
            nextRotation = Cosmetics.NextRotation(now);
            balance.text = Loc.F("{0} CRISTAUX", Profile.Data.crystals);

            UIKit.Clear(content);
            var area = UIKit.Stretch(UIKit.NewRect(content, "Tab"));
            if (compact)
            {
                ShowOffers(area, now);
                return;
            }

            countdown.gameObject.SetActive(tab == Tab.Offers);
            UIKit.Clear(tabsRow);
            foreach (var (t, label) in Tabs)
                UIKit.Size(UISkin.Button(tabsRow, Loc.T(label), () => Show(t), primary: t == tab, fontSize: 28, wings: false), -1, -1, 1);
            switch (tab)
            {
                case Tab.Offers: ShowOffers(area, now); break;
                case Tab.Collection: ShowCollection(area); break;
                case Tab.Races: ShowRaces(area); break;
                default: ShowCrystals(area); break;
            }
        }

        // ---------------- Offres du jour ----------------

        void ShowOffers(RectTransform area, DateTime now)
        {
            UIKit.HLayout(area, compact ? 12 : UIMetrics.TouchGap);
            foreach (var d in Cosmetics.Offers(now))
            {
                var card = UIKit.Panel(area, UIKit.CardColor, "Offer");
                UIKit.Size(card, -1, -1, 1);
                var v = UIKit.VLayout(card, compact ? 6 : 10);
                int pad = compact ? 8 : 14;
                v.padding = new RectOffset(pad, pad, pad, pad);
                UIKit.Size(UISkin.Text(card.transform, Cosmetics.RarityName(d.Rarity).ToUpperInvariant(), UIMetrics.TextMin,
                    Cosmetics.RarityColor(d.Rarity), UISkin.FontBold, TextAnchor.MiddleCenter), compact ? 26 : 30);
                UIKit.Size(Preview(card.transform, d), compact ? 130 : 150);
                if (!compact)
                    UIKit.Size(UISkin.Text(card.transform, Cosmetics.CategoryName(d.Category), UIMetrics.TextMin, UISkin.TextDim,
                        UISkin.FontBody, TextAnchor.MiddleCenter), 28);
                var name = UISkin.Text(card.transform, d.Name, compact ? 24 : 28, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter);
                name.verticalOverflow = VerticalWrapMode.Truncate;
                name.resizeTextForBestFit = true;
                name.resizeTextMinSize = 18;
                name.resizeTextMaxSize = name.fontSize;
                UIKit.Size(name, compact ? 62 : 60);
                UIKit.Spacer(card.transform).GetComponent<LayoutElement>().flexibleHeight = 1; // prix en bas de la carte

                int font = compact ? 24 : 28;
                Button b;
                if (Profile.Data.Owns(d)) b = EquipButton(card.transform, d, d.Category, font);
                else b = UISkin.Button(card.transform, compact ? $"{d.Price}" : Loc.F("{0} CRISTAUX", d.Price), () => AskBuy(d),
                    primary: true, fontSize: compact ? 30 : 28, wings: false);
                UIKit.Size(b, compact ? 72 : 80);
            }
        }

        void AskBuy(CosmeticDef d)
        {
            if (Profile.Data.crystals < d.Price)
            {
                if (compact) app.ShowShop(Tab.Crystals);
                else Show(Tab.Crystals);
                return;
            }
            Confirm(Loc.F("Acheter « {0} » pour {1} cristaux ?", d.Name, d.Price), () =>
            {
                if (Profile.Data.Buy(d, DateTime.UtcNow)) Profile.Save();
            });
        }

        void Confirm(string question, Action onYes)
        {
            if (confirm != null) Destroy(confirm);
            var overlay = UIKit.Overlay(screen, new Color(0, 0, 0, 0.6f));
            confirm = overlay.gameObject;
            var panel = UISkin.Panel(overlay.transform);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(800, 300));
            var v = UIKit.VLayout(panel, UIMetrics.TouchGap);
            v.padding = new RectOffset(50, 50, 40, 40);
            UIKit.Size(UISkin.Text(panel.transform, question, UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter), 100);
            var row = UIKit.Row(panel.transform, UIMetrics.MinTouch, UIMetrics.TouchGap);
            row.GetComponent<LayoutElement>().flexibleHeight = 0;
            UIKit.Size(UISkin.Button(row, Loc.T("ACHETER"), () =>
            {
                Destroy(confirm);
                onYes();
            }, primary: true, fontSize: UIMetrics.TextButton, wings: false), -1, -1, 1);
            UIKit.Size(UISkin.Button(row, Loc.T("ANNULER"), () => Destroy(confirm), fontSize: UIMetrics.TextButton, wings: false), -1, -1, 1);
        }

        // ---------------- Peuples ----------------

        /// <summary>Les races à débloquer : jouables ensuite en solo comme en ligne.</summary>
        void ShowRaces(RectTransform area)
        {
            UIKit.HLayout(area, UIMetrics.TouchGap);
            foreach (var race in RaceCatalog.All.Where(r => !r.Free))
            {
                var r = race;
                var card = UIKit.Panel(area, UIKit.CardColor, "Race");
                UIKit.Size(card, -1, -1, 1);
                var v = UIKit.VLayout(card, 6);
                v.padding = new RectOffset(14, 14, 12, 14);

                var face = UIKit.NewRect(card.transform, "Face").gameObject.AddComponent<Image>();
                face.sprite = UISkin.Sprite("tete_" + r.Id);
                if (face.sprite == null) face.sprite = UISkin.Sprite("emblem_" + r.Id);
                face.preserveAspect = true;
                face.raycastTarget = false;
                UIKit.Size(face, 120);
                var name = UISkin.Text(card.transform, r.Name.ToUpperInvariant(), 28, Color.Lerp(r.Color, Color.white, 0.4f), UISkin.FontTitle, TextAnchor.MiddleCenter);
                UIKit.Size(name, 36);
                UIKit.Size(UISkin.Text(card.transform, r.Tagline, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 28);

                // Ce que la race change en partie, chaque trait sur sa ligne.
                var traits = UISkin.Text(card.transform, string.Join("\n", r.Traits.Select(t => "• " + t)), UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody);
                traits.resizeTextForBestFit = true;
                traits.resizeTextMinSize = 16;
                traits.resizeTextMaxSize = UIMetrics.TextMin;
                UIKit.Size(traits, -1, -1, 0).flexibleHeight = 1;

                Button b;
                if (Profile.Data.OwnsRace(r))
                {
                    b = UISkin.Button(card.transform, Loc.T("DÉBLOQUÉ"), null, fontSize: 26, wings: false);
                    b.interactable = false;
                }
                else b = UISkin.Button(card.transform, Loc.F("{0} CRISTAUX", r.Price), () => AskBuyRace(r), primary: true, fontSize: 26, wings: false);
                UIKit.Size(b, 76);
            }
        }

        void AskBuyRace(RaceDef r)
        {
            if (Profile.Data.crystals < r.Price)
            {
                Show(Tab.Crystals);
                return;
            }
            Confirm(Loc.F("Débloquer les {0} pour {1} cristaux ? Vous pourrez les jouer en solo et en ligne.", r.Name, r.Price), () =>
            {
                if (!Profile.Data.BuyRace(r)) return;
                Profile.Save();
                back?.Invoke(); // venu du salon ou de la nouvelle partie : on y retourne, peuple débloqué
            });
        }

        // ---------------- Collection ----------------

        void ShowCollection(RectTransform area)
        {
            UIKit.VLayout(area, UIMetrics.TouchGap);
            var cats = UIKit.Row(area, 80, 10);
            cats.GetComponent<LayoutElement>().flexibleHeight = 0;
            foreach (var (c, label) in CollectionTabs)
                UIKit.Size(UISkin.Button(cats, Loc.T(label), () => { collectionCategory = c; Rebuild(); },
                    primary: c == collectionCategory, fontSize: 24, wings: false), -1, -1, 1);

            var holder = UIKit.NewRect(area, "List");
            holder.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            var list = UIKit.ScrollArea(holder, 10);

            var owned = Cosmetics.All.Where(x => x.Category == collectionCategory && Profile.Data.Owns(x))
                .OrderByDescending(x => x.Rarity).ThenBy(x => x.Name).ToList();
            CollectionRow(list, null);
            foreach (var d in owned) CollectionRow(list, d);
            if (owned.Count == 0)
                UIKit.Size(UISkin.Text(list, Loc.T("Aucun objet de cette catégorie pour l'instant : surveillez les offres du jour."),
                    UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 60);
        }

        /// <summary>Une ligne de la collection ; d null = apparence par défaut de la catégorie.</summary>
        void CollectionRow(Transform list, CosmeticDef d)
        {
            var card = UIKit.Panel(list, UIKit.CardColor, "Item");
            UIKit.Size(card, 110);
            var h = UIKit.HLayout(card, UIMetrics.TouchGap);
            h.padding = new RectOffset(14, 14, 10, 10);
            UIKit.Size(Preview(card.transform, d), -1, 150);
            string label = d == null
                ? $"<b>{Loc.T("Par défaut")}</b>\n<size={UIMetrics.TextMin}><color=#{UIKit.Hex(UISkin.TextDim)}>{Loc.T("Apparence d'origine")}</color></size>"
                : $"<b>{d.Name}</b>\n<size={UIMetrics.TextMin}><color=#{UIKit.Hex(Cosmetics.RarityColor(d.Rarity))}>{Cosmetics.RarityName(d.Rarity)}</color></size>";
            UIKit.Size(UISkin.Text(card.transform, label, 30, UISkin.TextSteel), -1, -1, 1);
            UIKit.Size(EquipButton(card.transform, d, collectionCategory), -1, 220);
        }

        static Button EquipButton(Transform parent, CosmeticDef d, CosmeticCategory c, int fontSize = 28)
        {
            bool on = Profile.Equipped(c) == d;
            var b = UISkin.Button(parent, Loc.T(on ? "ÉQUIPÉ" : "ÉQUIPER"), () =>
            {
                if (d == null) Profile.Data.Unequip(c);
                else Profile.Data.Equip(d);
                Profile.Save();
            }, primary: !on, fontSize: fontSize, wings: false);
            b.interactable = !on;
            return b;
        }

        // ---------------- Cristaux ----------------

        void ShowCrystals(RectTransform area)
        {
            UIKit.VLayout(area, UIMetrics.TouchGap);
            var row = UIKit.NewRect(area, "Packs");
            row.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            UIKit.HLayout(row, 24);
            var store = CrystalStore.Instance;
            for (int i = 0; i < Cosmetics.Packs.Length; i++)
            {
                var pack = Cosmetics.Packs[i];
                var card = UIKit.Panel(row, UIKit.CardColor, "Pack");
                UIKit.Size(card, -1, -1, 1);
                var v = UIKit.VLayout(card, 10);
                v.padding = new RectOffset(16, 16, 16, 16);
                var pic = UIKit.Panel(card.transform, new Color(0, 0, 0, 0.35f), "Preview").rectTransform;
                UIKit.Size(pic, 170);
                float k = 0.5f + 0.12f * i; // plus gros pack, plus gros cristal
                Img(pic, ProceduralArt.Glow, CrystalColor, new Vector2(0.5f - k / 2, 0.5f - k / 2), new Vector2(0.5f + k / 2, 0.5f + k / 2));
                Img(pic, ProceduralArt.Flare, Color.white, new Vector2(0.3f, 0.3f), new Vector2(0.7f, 0.7f));
                UIKit.Size(UISkin.Text(card.transform, $"{pack.Crystals}\n<size=24>{Loc.T("CRISTAUX")}</size>", 40, CrystalColor, UISkin.FontBold,
                    TextAnchor.MiddleCenter), 100);
                string price = store != null ? store.Price(pack) : null;
                var b = UISkin.Button(card.transform, price ?? "…", () => store.Buy(pack), primary: true, fontSize: 30, wings: false);
                b.interactable = price != null;
                UIKit.Size(b, 80);
            }
            string note = Loc.T(store != null && store.Ready ? "Paiement sécurisé par l'App Store." : "Connexion à l'App Store…");
            UIKit.Size(UISkin.Text(area, note, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 34);
        }

        // ---------------- Aperçus ----------------

        /// <summary>Aperçu d'un cosmétique, dessiné avec les images du jeu teintées à ses couleurs.</summary>
        static RectTransform Preview(Transform parent, CosmeticDef d)
        {
            var rt = UIKit.Panel(parent, new Color(0, 0, 0, 0.35f), "Preview").rectTransform;
            rt.gameObject.AddComponent<RectMask2D>();
            if (d == null)
            {
                UIKit.Stretch(UISkin.Text(rt, "—", 40, UISkin.TextDim, UISkin.FontBold, TextAnchor.MiddleCenter).rectTransform);
                return rt;
            }
            switch (d.Category)
            {
                case CosmeticCategory.Trail:
                    Img(rt, ProceduralArt.FadeRight, d.Secondary, new Vector2(0.2f, 0.4f), new Vector2(0.9f, 0.6f), keepAspect: false);
                    Img(rt, ProceduralArt.FadeRight, d.Primary, new Vector2(0.2f, 0.46f), new Vector2(0.75f, 0.54f), keepAspect: false);
                    Img(rt, ProceduralArt.Glow, Color.Lerp(d.Primary, Color.white, 0.5f), new Vector2(0.1f, 0.3f), new Vector2(0.3f, 0.7f));
                    break;
                case CosmeticCategory.FleetTint:
                    Img(rt, UISkin.Sprite("vaisseau_chasseur"), Color.Lerp(d.Primary, Color.white, 0.35f), new Vector2(0.1f, 0.1f), new Vector2(0.9f, 0.9f));
                    break;
                case CosmeticCategory.Explosion:
                    Img(rt, ProceduralArt.Glow, d.Primary, Vector2.zero, Vector2.one);
                    Img(rt, ProceduralArt.Ring, d.Secondary, new Vector2(0.1f, 0.1f), new Vector2(0.9f, 0.9f));
                    Img(rt, ProceduralArt.Glow, Color.Lerp(d.Secondary, Color.white, 0.5f), new Vector2(0.3f, 0.3f), new Vector2(0.7f, 0.7f));
                    break;
                case CosmeticCategory.Nebula:
                    Img(rt, ProceduralArt.Glow, d.Primary, new Vector2(-0.3f, -0.4f), new Vector2(0.8f, 1.3f), keepAspect: false);
                    Img(rt, ProceduralArt.Glow, new Color(d.Secondary.r, d.Secondary.g, d.Secondary.b, 0.7f), new Vector2(0.35f, -0.2f), new Vector2(1.3f, 1.1f), keepAspect: false);
                    break;
                case CosmeticCategory.Title:
                    UIKit.Stretch(UISkin.Text(rt, Loc.F("« {0} »", d.Name), 26, d.Primary, UISkin.FontTitle, TextAnchor.MiddleCenter).rectTransform, 8, 4, 8, 4);
                    break;
                case CosmeticCategory.ShipSkin:
                    Img(rt, ProceduralArt.Glow, new Color(d.Secondary.r, d.Secondary.g, d.Secondary.b, 0.6f), new Vector2(0.1f, 0f), new Vector2(0.9f, 1f));
                    Img(rt, UISkin.Sprite("vaisseau_destroyer"), d.Primary, new Vector2(0.05f, 0.05f), new Vector2(0.95f, 0.95f));
                    break;
                default:
                    Img(rt, UISkin.Sprite("bat_immeubles"), Color.Lerp(d.Primary, Color.white, 0.3f), new Vector2(0.1f, 0.05f), new Vector2(0.9f, 0.95f));
                    break;
            }
            return rt;
        }

        static Image Img(RectTransform parent, Sprite sprite, Color color, Vector2 min, Vector2 max, bool keepAspect = true)
        {
            var img = UIKit.NewRect(parent, "Image").gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.preserveAspect = keepAspect;
            img.raycastTarget = false;
            img.rectTransform.anchorMin = min;
            img.rectTransform.anchorMax = max;
            img.rectTransform.offsetMin = img.rectTransform.offsetMax = Vector2.zero;
            return img;
        }
    }
}

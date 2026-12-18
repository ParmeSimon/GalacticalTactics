using System;
using System.Linq;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Boutique, en écran complet à onglets : offres du jour et ensemble de la semaine, pass de saison, récompenses
    /// quotidiennes, peuples, collection et Cristaux (dont le pack de bienvenue). Dans le hub, une vitrine compacte
    /// (ShopScreen.Hub.cs) en montre l'essentiel.
    /// </summary>
    public partial class ShopScreen : MonoBehaviour
    {
        public static readonly Color CrystalColor = new(0.55f, 0.9f, 1f);
        static readonly Color StoneText = new(0.78f, 0.74f, 0.67f);
        static readonly Color Ribbon = new(0.85f, 0.18f, 0.22f);

        public enum Tab { Offers, Collection, Crystals, Races, Pass, Missions }

        static readonly (Tab tab, string label)[] Tabs =
        {
            (Tab.Offers, "OFFRES"), (Tab.Pass, "PASS"), (Tab.Missions, "QUOTIDIEN"), (Tab.Races, "PEUPLES"),
            (Tab.Collection, "COLLECTION"), (Tab.Crystals, "CRISTAUX"),
        };

        static readonly (CosmeticCategory category, string label)[] CollectionTabs =
        {
            (CosmeticCategory.Trail, "Traînées"), (CosmeticCategory.FleetTint, "Flottes"), (CosmeticCategory.Explosion, "Explosions"),
            (CosmeticCategory.Nebula, "Nébuleuses"), (CosmeticCategory.Title, "Titres"), (CosmeticCategory.ShipSkin, "Vaisseaux"),
            (CosmeticCategory.BuildingSkin, "Bâtiments"),
        };

        GameApp app;
        bool compact; // vitrine du hub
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
            UIKit.HLayout(tabsRow, 12);

            content = UIKit.Stretch(UIKit.NewRect(panel, "Content"), 50, 30, 50, 196);

            var backButton = UISkin.Button(screen, Loc.T("RETOUR"), () => (this.back ?? app.ShowHub)(), fontSize: UIMetrics.TextButton);
            UIKit.Place((RectTransform)backButton.transform, new Vector2(0, 0), new Vector2(100, 30), new Vector2(240, UIMetrics.MinTouch));
            countdown = UISkin.Text(screen, "", UIMetrics.TextBody, UISkin.TextWarm, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Place(countdown.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 48), new Vector2(760, 60));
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
            if (compact) { HubCountdown(now); return; }
            countdown.text = tab switch
            {
                Tab.Offers => Loc.F("Nouvelles offres dans {0:hh\\:mm\\:ss}", Cosmetics.NextRotation(now) - now),
                Tab.Pass => PassCountdown(now),
                Tab.Missions => Loc.F("Nouvelles missions dans {0:hh\\:mm\\:ss}", ShopOffers.NextDay(now) - now),
                Tab.Crystals when Profile.Data.WelcomeAvailable(now) && Profile.Data.WelcomeEnds is { } end =>
                    Loc.F("Pack de bienvenue : encore {0}", Remaining(end - now)),
                _ => "",
            };
        }

        /// <summary>Durée restante lisible : « 2 j 04:12:09 » ou « 04:12:09 ».</summary>
        static string Remaining(TimeSpan left)
        {
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            return left.TotalDays >= 1 ? Loc.F("{0} j {1:hh\\:mm\\:ss}", (int)left.TotalDays, left) : left.ToString("hh\\:mm\\:ss");
        }

        void Show(Tab t)
        {
            tab = t;
            Rebuild();
        }

        void Rebuild()
        {
            var now = DateTime.UtcNow;
            nextRotation = ShopOffers.NextDay(now); // offres du jour, missions, connexion : tout change à minuit UTC
            ShowBalance(balance, 46);

            UIKit.Clear(content);
            var area = UIKit.Stretch(UIKit.NewRect(content, "Tab"));
            if (compact)
            {
                BuildHub(area, now);
                return;
            }

            UIKit.Clear(tabsRow);
            int passBadge = Profile.Data.Claimable(PassSeason(now));
            int dailyBadge = Profile.Data.DailyClaimable(now);
            foreach (var (t, label) in Tabs)
            {
                string text = Loc.T(label);
                int badge = t == Tab.Pass ? passBadge : t == Tab.Missions ? dailyBadge : 0;
                if (badge > 0) text += $" <color=#{UIKit.Hex(UIKit.Gold)}>({badge})</color>";
                UIKit.Size(UISkin.Button(tabsRow, text, () => Show(t), primary: t == tab, fontSize: 26, wings: false), -1, -1, 1);
            }
            switch (tab)
            {
                case Tab.Offers: ShowOffers(area, now); break;
                case Tab.Collection: ShowCollection(area); break;
                case Tab.Races: ShowRaces(area); break;
                case Tab.Pass: ShowPass(area, now); break;
                case Tab.Missions: ShowMissions(area, now); break;
                default: ShowCrystals(area, now); break;
            }
        }

        // ---------------- Offres du jour ----------------

        void ShowOffers(RectTransform area, DateTime now)
        {
            UIKit.HLayout(area, 14);
            BundleCard(area, ShopOffers.WeeklyBundle(now), now);
            foreach (var d in Cosmetics.Offers(now)) OfferCard(area, d, small: false);
        }

        /// <summary>Carte d'une offre du jour : la toucher ouvre l'aperçu en action.</summary>
        void OfferCard(Transform parent, CosmeticDef d, bool small)
        {
            var card = UIKit.Panel(parent, UIKit.CardColor, "Offer");
            UIKit.Size(card, -1, -1, 1);
            var v = UIKit.VLayout(card, small ? 4 : 8);
            int pad = small ? 8 : 12;
            v.padding = new RectOffset(pad, pad, pad, pad);
            UIKit.Size(UISkin.Text(card.transform, Cosmetics.RarityName(d.Rarity).ToUpperInvariant(), small ? 20 : UIMetrics.TextMin,
                Cosmetics.RarityColor(d.Rarity), UISkin.FontBold, TextAnchor.MiddleCenter), small ? 24 : 30);
            var pic = Preview(card.transform, d);
            UIKit.Size(pic, -1, -1, 1).flexibleHeight = 1;
            var name = UISkin.Text(card.transform, d.Name, small ? 22 : 26, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter);
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 16;
            name.resizeTextMaxSize = name.fontSize;
            UIKit.Size(name, small ? 46 : 60);

            Button b;
            if (Profile.Data.Owns(d)) b = EquipButton(card.transform, d, d.Category, small ? 22 : 26);
            else b = PriceButton(card.transform, d.Price, () => AskBuy(d), small ? 26 : 30);
            UIKit.Size(b, small ? 60 : 80);

            var open = card.gameObject.AddComponent<Button>();
            open.transition = Selectable.Transition.None;
            open.onClick.AddListener(() => ShowItem(d));
        }

        void AskBuy(CosmeticDef d)
        {
            if (Profile.Data.crystals < d.Price)
            {
                MissingCrystals();
                return;
            }
            Confirm(Loc.F("Acheter « {0} » pour {1} cristaux ?", d.Name, d.Price), () =>
            {
                if (Profile.Data.Buy(d, DateTime.UtcNow)) Profile.Save();
            });
        }

        void MissingCrystals()
        {
            if (compact) app.ShowShop(Tab.Crystals);
            else Show(Tab.Crystals);
        }

        void Confirm(string question, Action onYes, string yes = null)
        {
            if (confirm != null) Destroy(confirm);
            var overlay = UIKit.Overlay(screen, new Color(0, 0, 0, 0.6f));
            confirm = overlay.gameObject;
            var panel = UISkin.Panel(overlay.transform);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860, 320));
            var v = UIKit.VLayout(panel, UIMetrics.TouchGap);
            v.padding = new RectOffset(50, 50, 40, 40);
            var text = UISkin.Text(panel.transform, question, UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter);
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = UIMetrics.TextMin;
            text.resizeTextMaxSize = UIMetrics.TextBody;
            UIKit.Size(text, 120);
            var row = UIKit.Row(panel.transform, UIMetrics.MinTouch, UIMetrics.TouchGap);
            row.GetComponent<LayoutElement>().flexibleHeight = 0;
            UIKit.Size(UISkin.Button(row, yes ?? Loc.T("ACHETER"), () =>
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
                else b = PriceButton(card.transform, r.Price, () => AskBuyRace(r), 30);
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
                UIKit.Size(UISkin.Text(list, Loc.T("Aucun objet de cette catégorie pour l'instant : surveillez les offres du jour et le pass de saison."),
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
                : $"<b>{d.Name}</b>\n<size={UIMetrics.TextMin}><color=#{UIKit.Hex(Cosmetics.RarityColor(d.Rarity))}>{Cosmetics.RarityName(d.Rarity)}</color>"
                  + (d.Exclusive ? $"<color=#{UIKit.Hex(UIKit.Gold)}>  •  {ExclusiveLabel(d)}</color>" : "") + "</size>";
            UIKit.Size(UISkin.Text(card.transform, label, 30, UISkin.TextSteel), -1, -1, 1);
            if (d != null)
                UIKit.Size(UISkin.Button(card.transform, Loc.T("VOIR"), () => ShowItem(d), fontSize: 26, wings: false), -1, 150);
            UIKit.Size(EquipButton(card.transform, d, collectionCategory), -1, 220);
        }

        static string ExclusiveLabel(CosmeticDef d) =>
            d.Season > 0 ? Loc.F("Exclusif saison {0}", d.Season) : Loc.T("Exclusif pack de bienvenue");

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

        // ---------------- Aperçus ----------------

        /// <summary>Aperçu fixe d'un cosmétique, dessiné avec les images du jeu teintées à ses couleurs.</summary>
        internal static RectTransform Preview(Transform parent, CosmeticDef d)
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
                    var title = UISkin.Text(rt, Loc.F("« {0} »", d.Name), 26, d.Primary, UISkin.FontTitle, TextAnchor.MiddleCenter);
                    title.resizeTextForBestFit = true; // un mot long ne se coupe plus en deux
                    title.resizeTextMinSize = 12;
                    title.resizeTextMaxSize = 26;
                    UIKit.Stretch(title.rectTransform, 8, 4, 8, 4);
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

        /// <summary>Bandeau de couleur posé sur une carte (« -30 % », « x2 »…).</summary>
        static void Tag(Transform parent, string text, Color color, Vector2 anchor, Vector2 offset, float width = 120)
        {
            var tag = UIKit.Panel(parent, color, "Tag");
            tag.raycastTarget = false;
            tag.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            UIKit.Place(tag.rectTransform, anchor, offset, new Vector2(width, 34));
            var label = UISkin.Text(tag.transform, text, 22, Color.white, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Stretch(label.rectTransform, 4, 0, 4, 0);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 14;
            label.resizeTextMaxSize = 22;
            label.raycastTarget = false;
        }
    }
}

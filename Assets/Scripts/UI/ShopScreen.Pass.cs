using System;
using System.Collections;
using System.Linq;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Onglet « Pass de saison » de la boutique : progression, frise des 40 paliers (voie premium en haut, gratuite en bas),
    /// récompenses à récupérer d'un toucher, achat du premium et des paliers.
    /// </summary>
    public partial class ShopScreen
    {
        const float TierWidth = 140f, TierGap = 10f, LaneWidth = 190f, NodeRow = 46f, CellGap = 8f, PlateHeight = 28f;
        static readonly Color PremiumFrame = new(1f, 0.78f, 0.35f, 0.95f);
        static readonly Color FreeFrame = new(0.45f, 0.6f, 0.85f, 0.7f);

        float passScroll = -1f; // position de la frise gardée d'une reconstruction à l'autre (après un retrait)
        ScrollRect passTrack;

        static SeasonDef PassSeason(DateTime now) => Profile.Data.Season(now) != null ? Seasons.Current(now) : null;

        string PassCountdown(DateTime now)
        {
            var s = Seasons.Current(now);
            if (s == null) return "";
            var left = s.End - now;
            return Loc.F("Fin de la saison dans {0} j {1:hh\\:mm\\:ss}", (int)left.TotalDays, left);
        }

        void ShowPass(RectTransform area, DateTime now)
        {
            UIKit.VLayout(area, 10);
            var season = PassSeason(now);
            if (season == null)
            {
                var next = Seasons.All.Where(x => x.Start > now).OrderBy(x => x.Start).FirstOrDefault();
                string text = next != null
                    ? Loc.F("La saison {0} « {1} » commence le {2:dd/MM/yyyy}.", next.Number, next.Name, next.Start)
                    : Loc.T("La prochaine saison arrive bientôt.");
                UIKit.Size(UISkin.Text(area, text, UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBold, TextAnchor.MiddleCenter), -1, -1, 1)
                    .flexibleHeight = 1;
                return;
            }
            var p = Profile.Data.season;
            int level = Seasons.Level(p.xp);
            int claimable = Profile.Data.Claimable(season);

            // ---- En-tête : saison, palier, achats ----
            var head = UIKit.Row(area, UIMetrics.MinTouch, UIMetrics.TouchGap);
            head.GetComponent<LayoutElement>().flexibleHeight = 0;
            string seasonColor = UIKit.Hex(season.Primary);
            string progress = level >= Seasons.TierCount
                ? Loc.T("Pass terminé : toutes les récompenses sont débloquées.")
                : Loc.F("{0} / {1} XP vers le palier {2}", Seasons.XpInLevel(p.xp), Seasons.TierXp, level + 1);
            var info = UISkin.Text(head, $"<size=34><color=#{seasonColor}>{Loc.F("SAISON {0} · {1}", season.Number, season.Name.ToUpperInvariant())}</color></size>\n"
                + $"<size={UIMetrics.TextMin}>{Loc.F("PALIER {0} / {1}", level, Seasons.TierCount)}   <color=#{UIKit.Hex(UISkin.TextDim)}>{progress}</color></size>",
                UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontTitle);
            info.resizeTextForBestFit = true;
            info.resizeTextMinSize = UIMetrics.TextMin;
            info.resizeTextMaxSize = 34;
            UIKit.Size(info, -1, -1, 1);

            if (claimable > 0)
                UIKit.Size(UISkin.Button(head, Loc.F("TOUT RÉCUPÉRER ({0})", claimable), () =>
                {
                    if (Profile.Data.ClaimAll(season) > 0) Profile.Save();
                }, primary: true, fontSize: 26, wings: false), -1, 280);
            if (level < Seasons.TierCount)
                UIKit.Size(UISkin.Button(head, Loc.F("+1 PALIER · {0}", Seasons.TierSkipPrice), () => AskBuyTier(), fontSize: 26, wings: false), -1, 230);
            if (!p.premium)
                UIKit.Size(UISkin.Button(head, Loc.F("PASS PREMIUM · {0}", Seasons.PremiumPrice), () => AskBuyPremium(season),
                    primary: true, fontSize: 26, wings: false), -1, 300);
            else
                UIKit.Size(UISkin.Text(head, Loc.T("★ PREMIUM ACTIF"), 28, UIKit.Gold, UISkin.FontBold, TextAnchor.MiddleCenter), -1, 240);

            // ---- Barre d'expérience du palier en cours ----
            var bar = UIKit.Panel(area, new Color(0, 0, 0, 0.5f), "Xp").rectTransform;
            UIKit.Size(bar, 14).flexibleHeight = 0;
            var fill = UIKit.Panel(bar, season.Primary, "Fill").rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(Seasons.XpInLevel(p.xp) / (float)Seasons.TierXp, 1f);
            fill.offsetMin = fill.offsetMax = Vector2.zero;

            // ---- Frise des paliers : en-têtes des voies à gauche, paliers qui défilent à droite ----
            var track = UIKit.NewRect(area, "Track");
            track.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            UIKit.HLayout(track, 12);

            var lanes = UIKit.NewRect(track, "Lanes");
            var lanesSize = UIKit.Size(lanes, -1, LaneWidth);
            lanesSize.flexibleWidth = 0;
            UIKit.VLayout(lanes, CellGap);
            UIKit.Size(UIKit.Spacer(lanes), NodeRow);
            LaneHeader(lanes, season, premium: true);
            LaneHeader(lanes, season, premium: false);

            var holder = UIKit.NewRect(track, "Tiers");
            UIKit.Size(holder, -1, -1, 1);
            var tiers = HorizontalScroll(holder, TierGap, out passTrack);
            foreach (var t in season.Tiers) TierColumn(tiers, season, t, level);

            float target = passScroll >= 0 ? passScroll : Mathf.Clamp01((level - 2) / (float)(Seasons.TierCount - 6));
            StartCoroutine(ScrollTo(passTrack, target));
            passTrack.onValueChanged.AddListener(v => passScroll = v.x);
        }

        /// <summary>En-tête d'une voie : cadre teinté, nom, et ce qu'elle contient (premium non acheté : touche pour l'acheter).</summary>
        void LaneHeader(Transform parent, SeasonDef season, bool premium)
        {
            bool owned = !premium || Profile.Data.season.premium;
            Color accent = premium ? UIKit.Gold : FreeFrame;
            var frame = UIKit.Panel(parent, new Color(accent.r, accent.g, accent.b, premium ? 0.85f : 0.55f), premium ? "PremiumLane" : "FreeLane");
            UIKit.Size(frame, -1, -1, 1).flexibleHeight = 1;
            var inner = UIKit.Stretch(UIKit.Panel(frame.transform, new Color(0.035f, 0.045f, 0.09f, 1f), "Inner").rectTransform, 2, 2, 2, 2);
            var tint = UIKit.Stretch(UIKit.Panel(inner, new Color(accent.r, accent.g, accent.b, premium ? 0.16f : 0.08f), "Tint").rectTransform);
            tint.GetComponent<Image>().raycastTarget = false;

            string title = premium ? Loc.T("PREMIUM") : Loc.T("GRATUIT");
            string note = premium
                ? (owned ? Loc.T("★ ACTIF") : Loc.F("{0} exclusifs\n+ {1} cristaux", season.PremiumCosmetics.Count(), season.PremiumCrystals))
                : Loc.T("Pour tous");
            var name = UISkin.Text(inner, title, 28, premium ? UIKit.Gold : UISkin.TextWarm, UISkin.FontTitle, TextAnchor.MiddleCenter);
            UIKit.Place(name.rectTransform, new Vector2(0.5f, 1f), new Vector2(0, -30), new Vector2(LaneWidth - 16, 36));
            var sub = UISkin.Text(inner, note, 20, premium && owned ? UIKit.Gold : UISkin.TextDim, UISkin.FontBold, TextAnchor.UpperCenter);
            sub.resizeTextForBestFit = true;
            sub.resizeTextMinSize = 16;
            sub.resizeTextMaxSize = 20;
            UIKit.Stretch(sub.rectTransform, 8, 8, 8, 52);

            if (!owned)
            {
                Icon(inner, "lock", UIKit.Gold, new Vector2(0f, 1f), 26, new Vector2(20, -20));
                var button = frame.gameObject.AddComponent<Button>();
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => AskBuyPremium(season));
            }
        }

        static IEnumerator ScrollTo(ScrollRect scroll, float x)
        {
            yield return null; // la mise en page doit être faite
            if (scroll != null) scroll.horizontalNormalizedPosition = x;
        }

        /// <summary>Zone défilante horizontale (frise) ; renvoie le conteneur des colonnes.</summary>
        static RectTransform HorizontalScroll(RectTransform parent, float spacing, out ScrollRect scroll)
        {
            var viewport = UIKit.Stretch(UIKit.NewRect(parent, "Viewport"));
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear; // pour recevoir le glisser
            var content = UIKit.NewRect(viewport, "Content");
            content.anchorMin = new Vector2(0, 0);
            content.anchorMax = new Vector2(0, 1);
            content.pivot = new Vector2(0, 0.5f);
            content.offsetMin = content.offsetMax = Vector2.zero;
            var h = UIKit.HLayout(content, spacing);
            h.childForceExpandHeight = true;
            h.childControlHeight = true;
            content.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll = parent.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = viewport;
            scroll.content = content;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            return content;
        }

        void TierColumn(Transform parent, SeasonDef season, SeasonTier t, int level)
        {
            var col = UIKit.NewRect(parent, "Tier" + t.Level);
            UIKit.Size(col, -1, TierWidth);
            UIKit.VLayout(col, CellGap);
            bool reached = level >= t.Level;

            // Nœud du palier sur le fil de progression (le fil déborde dans l'espace entre colonnes pour être continu).
            var node = UIKit.NewRect(col, "Node");
            UIKit.Size(node, NodeRow);
            var line = UIKit.Panel(node, reached ? season.Primary : new Color(1, 1, 1, 0.12f), "Line").rectTransform;
            line.GetComponent<Image>().sprite = null;
            line.anchorMin = new Vector2(0, 0.5f);
            line.anchorMax = new Vector2(1, 0.5f);
            line.offsetMin = new Vector2(t.Level == 1 ? TierWidth / 2f : -TierGap / 2f, -3);
            line.offsetMax = new Vector2(t.Level == Seasons.TierCount ? -TierWidth / 2f : TierGap / 2f, 3);
            bool current = t.Level == level;
            float size = current ? 44 : 34;
            var dot = UIKit.Panel(node, current ? UIKit.Gold : reached ? season.Primary : new Color(0.16f, 0.18f, 0.26f, 1f), "Dot");
            UIKit.Place(dot.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size));
            var number = UISkin.Text(dot.transform, t.Level.ToString(), current ? 24 : 20,
                current || reached ? new Color(0.04f, 0.05f, 0.1f) : UISkin.TextDim, UISkin.FontBold, TextAnchor.MiddleCenter);
            UIKit.Stretch(number.rectTransform);

            RewardCell(col, season, t, premium: true, reached);
            RewardCell(col, season, t, premium: false, reached);
        }

        void RewardCell(Transform parent, SeasonDef season, SeasonTier t, bool premium, bool reached)
        {
            var reward = premium ? t.Premium : t.Free;
            var frame = UIKit.Panel(parent, premium ? PremiumFrame : FreeFrame, premium ? "Premium" : "Free");
            UIKit.Size(frame, -1, -1, 1).flexibleHeight = 1;
            if (reward == null)
            {
                // Palier sans récompense sur cette voie : simple repère discret, pas de case vide.
                frame.color = Color.clear;
                var mark = UIKit.Panel(frame.transform, new Color(1, 1, 1, 0.1f), "Empty");
                UIKit.Place(mark.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(10, 10));
                return;
            }

            bool claimed = Profile.Data.Claimed(t, premium);
            bool canClaim = Profile.Data.CanClaim(season, t, premium);
            bool locked = premium && !Profile.Data.season.premium;

            var inner = UIKit.Stretch(UIKit.Panel(frame.transform, new Color(0.035f, 0.045f, 0.09f, 1f), "Inner").rectTransform, 2, 2, 2, 2);
            var d = reward.Cosmetic;
            Color accent = d != null ? Cosmetics.RarityColor(d.Rarity) : CrystalColor;
            // Lueur de la rareté (ou du cristal) derrière l'objet.
            Img(inner, ProceduralArt.Glow, new Color(accent.r, accent.g, accent.b, 0.28f), new Vector2(0.05f, 0.2f), new Vector2(0.95f, 1f), keepAspect: false);

            // Plaque du bas : rareté, ou nombre de Cristaux.
            var plate = UIKit.Panel(inner, new Color(0, 0, 0, 0.45f), "Plate").rectTransform;
            plate.anchorMin = new Vector2(0, 0);
            plate.anchorMax = new Vector2(1, 0);
            plate.pivot = new Vector2(0.5f, 0);
            plate.offsetMin = new Vector2(4, 4);
            plate.offsetMax = new Vector2(-4, 4 + PlateHeight);
            var pic = UIKit.Stretch(UIKit.NewRect(inner, "Pic"), 8, PlateHeight + 8, 8, 8);
            if (d != null)
            {
                UIKit.Stretch(Preview(pic, d));
                var rarity = UISkin.Text(plate, Cosmetics.RarityName(d.Rarity).ToUpperInvariant(), 18, accent, UISkin.FontBold, TextAnchor.MiddleCenter);
                UIKit.Stretch(rarity.rectTransform);
            }
            else
            {
                Img(pic, CrystalSprite, Color.white, new Vector2(0.1f, 0f), new Vector2(0.9f, 1f));
                var amount = UISkin.Text(plate, $"{reward.Crystals}", 22, CrystalColor, UISkin.FontBold, TextAnchor.MiddleCenter);
                UIKit.Stretch(amount.rectTransform);
                AttachCrystal(amount, 22);
            }

            if (claimed)
            {
                UIKit.Stretch(UIKit.Panel(inner, new Color(0, 0, 0, 0.6f), "Done").rectTransform).GetComponent<Image>().raycastTarget = false;
                Icon(inner, "diplo_coche", UIKit.Good, new Vector2(0.5f, 0.55f), 52);
            }
            else if (!reached || locked)
            {
                UIKit.Stretch(UIKit.Panel(inner, new Color(0, 0, 0, reached ? 0.3f : 0.45f), "Dim").rectTransform).GetComponent<Image>().raycastTarget = false;
                if (locked)
                {
                    // Pastille de cadenas dans le coin, hors de l'image.
                    var badge = UIKit.Panel(frame.transform, new Color(0.05f, 0.05f, 0.08f, 0.95f), "Lock");
                    badge.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                    UIKit.Place(badge.rectTransform, new Vector2(1f, 1f), new Vector2(-6, -6), new Vector2(30, 30));
                    badge.raycastTarget = false;
                    Icon(badge.transform, "lock", UIKit.Gold, new Vector2(0.5f, 0.5f), 20);
                }
            }
            else if (canClaim)
            {
                var halo = Icon(frame.transform, "diplo_halo", season.Primary, new Vector2(0.5f, 0.5f), TierWidth + 40);
                halo.transform.SetAsFirstSibling();
                halo.gameObject.AddComponent<PassPulse>();
                frame.color = Color.Lerp(season.Primary, Color.white, 0.3f);
                var tag = UIKit.Panel(inner, new Color(season.Primary.r, season.Primary.g, season.Primary.b, 0.95f), "Claim").rectTransform;
                UIKit.Place(tag, new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(TierWidth - 20, 26));
                tag.GetComponent<Image>().raycastTarget = false;
                var label = UISkin.Text(tag, Loc.T("RÉCUPÉRER"), 18, new Color(0.04f, 0.05f, 0.1f), UISkin.FontBold, TextAnchor.MiddleCenter);
                UIKit.Stretch(label.rectTransform);
            }

            var button = frame.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() =>
            {
                if (canClaim)
                {
                    if (Profile.Data.Claim(season, t, premium)) Profile.Save();
                    return;
                }
                ShowReward(season, t, reward, premium);
            });
        }

        /// <summary>Détail d'une récompense : grand aperçu, et de quoi l'obtenir.</summary>
        void ShowReward(SeasonDef season, SeasonTier t, SeasonReward reward, bool premium)
        {
            if (confirm != null) Destroy(confirm);
            var overlay = UIKit.Overlay(screen, new Color(0, 0, 0, 0.7f));
            confirm = overlay.gameObject;
            overlay.gameObject.AddComponent<Button>().onClick.AddListener(() => Destroy(confirm));
            var panel = UISkin.Panel(overlay.transform);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820, 560));
            var v = UIKit.VLayout(panel, 12);
            v.padding = new RectOffset(50, 50, 36, 36);

            var d = reward.Cosmetic;
            string title = d != null ? d.Name : Loc.F("{0} CRISTAUX", reward.Crystals);
            UIKit.Size(UISkin.Text(panel.transform, title, 36, d != null ? Cosmetics.RarityColor(d.Rarity) : CrystalColor, UISkin.FontTitle,
                TextAnchor.MiddleCenter), 50);
            if (d != null)
                UIKit.Size(Preview(panel.transform, d), 220);
            else
            {
                var pic = UIKit.Panel(panel.transform, new Color(0, 0, 0, 0.35f), "Crystal").rectTransform;
                UIKit.Size(pic, 220);
                Img(pic, ProceduralArt.Glow, new Color(0.2f, 0.5f, 1f, 0.5f), new Vector2(0.25f, 0f), new Vector2(0.75f, 1f));
                Img(pic, PackSprite(reward.Crystals >= 100 ? 1 : 0), Color.white, new Vector2(0.3f, 0.02f), new Vector2(0.7f, 0.98f));
            }
            string where = Loc.F("Palier {0} • voie {1}", t.Level, Loc.T(premium ? "premium" : "gratuite"));
            if (d != null) where = $"{Cosmetics.RarityName(d.Rarity)} • {Cosmetics.CategoryName(d.Category)}\n{where} • {Loc.T("exclusif, jamais en boutique")}";
            UIKit.Size(UISkin.Text(panel.transform, where, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleCenter), 64);

            var row = UIKit.Row(panel.transform, UIMetrics.MinTouch, UIMetrics.TouchGap);
            row.GetComponent<LayoutElement>().flexibleHeight = 0;
            if (premium && !Profile.Data.season.premium)
                UIKit.Size(UISkin.Button(row, Loc.F("PASS PREMIUM · {0}", Seasons.PremiumPrice), () =>
                {
                    Destroy(confirm);
                    AskBuyPremium(season);
                }, primary: true, fontSize: UIMetrics.TextMin + 4, wings: false), -1, -1, 1);
            else if (Profile.Data.Claimed(t, premium))
                UIKit.Size(UISkin.Text(row, Loc.T("Déjà récupéré."), UIMetrics.TextBody, UIKit.Good, UISkin.FontBold, TextAnchor.MiddleCenter), -1, -1, 1);
            else
            {
                int missing = Math.Max(0, (t.Level - 1) * Seasons.TierXp - Profile.Data.season.xp);
                UIKit.Size(UISkin.Text(row, Loc.F("Encore {0} XP : jouez pour l'atteindre.", missing), UIMetrics.TextMin, UISkin.TextSteel,
                    UISkin.FontBold, TextAnchor.MiddleCenter), -1, -1, 1);
            }
            UIKit.Size(UISkin.Button(row, Loc.T("FERMER"), () => Destroy(confirm), fontSize: UIMetrics.TextMin + 4, wings: false), -1, 220);
        }

        void AskBuyPremium(SeasonDef season)
        {
            if (Profile.Data.crystals < Seasons.PremiumPrice)
            {
                Show(Tab.Crystals);
                return;
            }
            var best = season.Showcase;
            Confirm(Loc.F("Pass premium de la saison « {0} » : {1} cosmétiques exclusifs, dont « {2} », et {3} cristaux à gagner. Le débloquer pour {4} cristaux ?",
                season.Name, season.PremiumCosmetics.Count(), best?.Name ?? "", season.PremiumCrystals, Seasons.PremiumPrice), () =>
            {
                if (!Profile.Data.BuyPremium(DateTime.UtcNow)) return;
                Profile.Data.ClaimAll(season); // les paliers déjà atteints sont donnés tout de suite
                Profile.Save();
            });
        }

        void AskBuyTier()
        {
            if (Profile.Data.crystals < Seasons.TierSkipPrice)
            {
                Show(Tab.Crystals);
                return;
            }
            Confirm(Loc.F("Passer directement au palier suivant pour {0} cristaux ?", Seasons.TierSkipPrice), () =>
            {
                if (Profile.Data.BuyTier(DateTime.UtcNow)) Profile.Save();
            });
        }
    }
}

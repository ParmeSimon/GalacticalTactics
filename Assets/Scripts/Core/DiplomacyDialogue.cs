using System.Collections.Generic;

namespace GalacticTactics.Core
{
    /// <summary>Ce que le joueur vient de faire dans l'écran de diplomatie (jamais sauvegardé).</summary>
    public enum DiploEvent
    {
        Accueil,            // ouverture de la communication
        Accepte,            // un accord vient d'être signé
        Refuse,             // le joueur a demandé un accord que leur opinion ne permet pas
        Cadeau,             // argent reçu du joueur
        GuerreDeclaree,     // le joueur rompt la paix
        PropositionRefusee, // le joueur a refusé leur offre
    }

    /// <summary>
    /// Dirigeant de chaque race et ce qu'il répond au joueur. Les règles sont dans Diplomacy, ici il n'y a que des textes.
    /// Contraintes : 110 caractères au plus par réplique (écran de téléphone), latin de base et accents français,
    /// et rien qui suppose le genre du joueur.
    /// </summary>
    public static class DiplomacyDialogue
    {
        /// <summary>Opinion à partir de laquelle un ennemi parle avec haine (même palier que Diplomacy.OpinionName).</summary>
        const float HateOpinion = -50;

        enum Mood { Vaincu, OffrePaix, OffreCommerce, OffreAlliance, Allie, PaixCommerce, Paix, Trahi, Haine, GuerreFroide, Neutre }

        class Voice
        {
            public string Name, Title;
            public Dictionary<Mood, string[]> Greetings;     // variantes pour chaque situation
            public Dictionary<DiploEvent, string> Reactions; // tous les événements sauf Accueil
        }

        // ---------------- Choix de la réplique ----------------

        public static string LeaderName(string raceId) => Loc.T(Of(raceId).Name);
        public static string LeaderTitle(string raceId) => Loc.T(Of(raceId).Title);

        /// <summary>Réplique du dirigeant. Toujours la même tant que la situation ne change pas.</summary>
        public static string Line(GameState s, EmpireData e, DiploEvent ev)
        {
            var voice = Of(e.raceId);
            var mood = MoodOf(s, e);
            bool betrayed = mood == Mood.Trahi && ev == DiploEvent.Refuse; // il dit pourquoi il refuse
            if (mood != Mood.Vaincu && !betrayed && voice.Reactions.TryGetValue(ev, out var reaction)) return Loc.T(reaction);
            var lines = voice.Greetings[mood];
            int i = Variant(s.seed, e.id, (int)mood, lines.Length);
            if (betrayed) i = (i + 1) % lines.Length; // insister donne l'autre réplique
            return Loc.T(lines[i]);
        }

        static Mood MoodOf(GameState s, EmpireData e)
        {
            if (!Diplomacy.IsAlive(s, e)) return Mood.Vaincu;
            switch (e.offer)
            {
                case Treaty.Paix: return Mood.OffrePaix;
                case Treaty.Commerce: return Mood.OffreCommerce;
                case Treaty.Alliance: return Mood.OffreAlliance;
            }
            if (e.relation == Relation.Alliance) return Mood.Allie;
            if (e.relation == Relation.Paix) return e.trade ? Mood.PaixCommerce : Mood.Paix;
            if (e.distrust > 0) return Mood.Trahi;
            if (e.opinion <= HateOpinion) return Mood.Haine;
            return e.relation == Relation.Neutre ? Mood.Neutre : Mood.GuerreFroide;
        }

        /// <summary>Variante fixe pour une partie, un empire et une situation : l'écran peut se redessiner sans changer de texte.</summary>
        static int Variant(int seed, int empireId, int mood, int count)
        {
            unchecked
            {
                uint h = (uint)seed * 2654435761u + (uint)empireId * 7919u + (uint)mood * 104729u;
                h = (h ^ (h >> 15)) * 2246822519u;
                return (int)((h ^ (h >> 13)) % (uint)count);
            }
        }

        static Voice Of(string raceId) =>
            raceId != null && Voices.TryGetValue(raceId, out var v) ? v : Unknown;

        // ---------------- Textes ----------------

        static readonly Dictionary<string, Voice> Voices = new()
        {
            // Marchands polis : tout est contrat, dette ou bénéfice. Vouvoiement.
            ["solarien"] = new Voice
            {
                Name = "Alix Valmore", Title = "Porte-parole des Grands Comptoirs",
                Greetings = new()
                {
                    [Mood.Vaincu] = new[]
                    {
                        "Nos comptoirs sont vides, nos mondes perdus. Permettez que je ferme le registre avec dignité.",
                        "La maison solarienne a fait faillite. Vous fûtes, hélas, notre plus coûteux investissement.",
                    },
                    [Mood.OffrePaix] = new[]
                    {
                        "Cette guerre ruine nos deux maisons. Je vous propose la paix, à des conditions honorables.",
                        "Parlons chiffres : la paix coûte moins cher qu'une flotte. Accepteriez-vous de la signer ?",
                    },
                    [Mood.OffreCommerce] = new[]
                    {
                        "Nos cargos sont prêts. Un accord commercial nous enrichirait mutuellement : signons-nous ?",
                        "J'ai pris la liberté de rédiger un accord commercial. Vous verrez, les marges sont superbes.",
                    },
                    [Mood.OffreAlliance] = new[]
                    {
                        "Nos intérêts ne font plus qu'un. Les Grands Comptoirs vous proposent une alliance en bonne et due forme.",
                        "La confiance est notre monnaie la plus rare. Je vous l'offre : scellons une alliance.",
                    },
                    [Mood.Allie] = new[]
                    {
                        "Quel plaisir de vous revoir ! Nos radars et nos meilleurs crus sont à votre disposition.",
                        "Pour nos alliés, la porte des Comptoirs n'est jamais close. Que puis-je pour vous ?",
                    },
                    [Mood.PaixCommerce] = new[]
                    {
                        "Les cargos arrivent à l'heure et les comptes sont justes. J'adore travailler avec vous.",
                        "Notre accord fructifie à merveille. Auriez-vous une autre affaire à me soumettre ?",
                    },
                    [Mood.Paix] = new[]
                    {
                        "La paix est un excellent placement. Puis-je vous intéresser à d'autres affaires ?",
                        "Soyez sans crainte, nos canons sont rangés. Nos catalogues, eux, restent grands ouverts.",
                    },
                    [Mood.Trahi] = new[]
                    {
                        "Votre signature ne vaut plus rien ici. Seul l'argent comptant rouvrira nos registres.",
                        "Nous avions un contrat. Vous l'avez déchiré. Aucun autre ne sera signé avant longtemps.",
                    },
                    [Mood.Haine] = new[]
                    {
                        "Chaque vaisseau que vous avez détruit figure dans nos livres. Vous paierez, intérêts compris.",
                        "Épargnez-moi vos politesses. Votre crédit est épuisé, et votre tête est mise à prix.",
                    },
                    [Mood.Neutre] = new[]
                    {
                        "Nous ne nous connaissons pas encore. Les meilleurs contrats commencent souvent ainsi.",
                        "Ni amis ni ennemis : des clients potentiels. Que proposez-vous ?",
                    },
                    [Mood.GuerreFroide] = new[]
                    {
                        "Nous sommes en guerre, ce qui n'empêche pas la courtoisie. Auriez-vous une offre à formuler ?",
                        "Regrettable conflit. Un geste de votre part, et nous pourrions ouvrir les négociations.",
                    },
                },
                Reactions = new()
                {
                    [DiploEvent.Accepte] = "Marché conclu ! Mes notaires sont ravis, et les vôtres le seront bientôt.",
                    [DiploEvent.Refuse] = "Votre offre est charmante, mais votre crédit auprès de nous reste insuffisant.",
                    [DiploEvent.Cadeau] = "Quelle délicate attention ! Je l'inscris aussitôt dans la colonne des amitiés.",
                    [DiploEvent.GuerreDeclaree] = "Rupture de contrat ? Soit. Les pénalités vous seront livrées par nos croiseurs.",
                    [DiploEvent.PropositionRefusee] = "Dommage, l'offre était sincère. Je garde le dossier ouvert, au cas où.",
                },
            },

            // Guerriers brusques : phrases hachées, honneur et force. Tutoiement.
            ["kraal"] = new Voice
            {
                Name = "Varkhan", Title = "Seigneur de guerre des clans",
                Greetings = new()
                {
                    [Mood.Vaincu] = new[]
                    {
                        "Mes clans sont morts debout. Tu as gagné. Maintenant, tais-toi et laisse brûler nos bûchers.",
                        "Plus de mondes. Plus de lames. Raconte au moins que les Kraal ont bien combattu.",
                    },
                    [Mood.OffrePaix] = new[]
                    {
                        "Ton peuple sait mordre. Ça mérite le respect. La paix, maintenant. Je ne le dirai pas deux fois.",
                        "Assez de sang entre nous. Je t'offre la paix. Prends-la avant que mes clans changent d'avis.",
                    },
                    [Mood.OffreCommerce] = new[]
                    {
                        "Mes forges ont faim, tes soutes sont pleines. Faisons du commerce. Et pas d'arnaque !",
                        "Un accord commercial. Ton métal contre le nôtre. Compte bien, car moi je compterai.",
                    },
                    [Mood.OffreAlliance] = new[]
                    {
                        "Ton peuple se bat comme un clan. Alors, rejoins le clan ! Je t'offre l'alliance, par le sang.",
                        "Une alliance. Tes ennemis seront mes proies, les miens seront les tiennes. Ta réponse ?",
                    },
                    [Mood.Allie] = new[]
                    {
                        "Ha ! Le clan te salue. Montre-moi qui t'ennuie et il cessera de respirer.",
                        "Nos griffes sont tes griffes. Alors, on attaque qui aujourd'hui ?",
                    },
                    [Mood.PaixCommerce] = new[]
                    {
                        "Ton métal est bon. Mes forgerons grognent moins. Continue comme ça.",
                        "Le commerce marche. C'est moins drôle que la guerre, mais ça paie les lames.",
                    },
                    [Mood.Paix] = new[]
                    {
                        "J'ai donné ma parole, mes clans restent chez eux. Ils s'ennuient. Parle vite.",
                        "La paix tient. Ne la confonds pas avec de la faiblesse. Que veux-tu ?",
                    },
                    [Mood.Trahi] = new[]
                    {
                        "Traître ! Ta parole vaut moins que la boue. Garde tes traités, montre ton or.",
                        "Tu as frappé un clan qui t'avait tendu la main. On n'oublie pas. On ne signe plus.",
                    },
                    [Mood.Haine] = new[]
                    {
                        "Toi ! Je ferai de tes drapeaux un tapis et de ta capitale un cratère !",
                        "Ton nom est gravé sur chaque obus de mes chars. Viens donc lire de plus près !",
                    },
                    [Mood.Neutre] = new[]
                    {
                        "Ni guerre ni paix entre nous. Pour l'instant. Dis ce que tu veux, étranger.",
                        "Je ne t'ai pas encore attaqué. Remercie mes clans et parle vite.",
                    },
                    [Mood.GuerreFroide] = new[]
                    {
                        "Tu appelles au lieu de te battre ? Parle. Mes chars tournent déjà.",
                        "Rien de personnel. Tu as des mondes, je les veux. Montre ta force ou écarte-toi.",
                    },
                },
                Reactions = new()
                {
                    [DiploEvent.Accepte] = "C'est dit, c'est juré. Un Kraal ne trahit pas sa parole. Et toi ?",
                    [DiploEvent.Refuse] = "Non ! Les clans ne te respectent pas assez. Gagne ça d'abord.",
                    [DiploEvent.Cadeau] = "De l'or ? Hmph. Ça fera des canons. Mes clans s'en souviendront.",
                    [DiploEvent.GuerreDeclaree] = "ENFIN ! Sonnez les cornes ! Ton peuple va apprendre ce que pèse un char kraal !",
                    [DiploEvent.PropositionRefusee] = "Tu craches sur ma main tendue ? La prochaine fois, elle tiendra une lame.",
                },
            },

            // Psychiques poétiques : marées, courants, rêves. Vouvoiement.
            ["ithari"] = new Voice
            {
                Name = "Sélunei", Title = "Voix des courants profonds",
                Greetings = new()
                {
                    [Mood.Vaincu] = new[]
                    {
                        "Nos océans se sont tus. Il ne reste de nous qu'une onde, et bientôt, même elle s'éteindra.",
                        "La marée s'est retirée pour toujours. Écoutez ce silence : il portait autrefois nos chants.",
                    },
                    [Mood.OffrePaix] = new[]
                    {
                        "J'ai rêvé d'une mer sans épaves. Faisons la paix, et que ce rêve devienne rivage.",
                        "Trop de voix se sont éteintes dans le courant. Acceptez la paix, que l'eau redevienne claire.",
                    },
                    [Mood.OffreCommerce] = new[]
                    {
                        "Les courants unissent nos ports. Laissons-y voguer le commerce, comme la pluie rejoint la mer.",
                        "Vos richesses, nos marées : un accord commercial les ferait danser ensemble. Le voulez-vous ?",
                    },
                    [Mood.OffreAlliance] = new[]
                    {
                        "Vos pensées résonnent avec les nôtres. Que deux fleuves n'en fassent qu'un : formons une alliance.",
                        "J'ai vu nos voiles côte à côte sous mille soleils. Cette alliance, l'entendez-vous vous appeler ?",
                    },
                    [Mood.Allie] = new[]
                    {
                        "Je sentais votre venue, comme on sent la marée. Notre regard porte loin, et il est vôtre.",
                        "Nos esprits veillent sur vos étoiles pendant que vos mondes dorment. Que murmurez-vous ?",
                    },
                    [Mood.PaixCommerce] = new[]
                    {
                        "Vos navires tracent dans nos eaux un sillage d'argent. Il est doux à contempler.",
                        "Le courant porte vos trésors vers nous et les nôtres vers vous. Ainsi respire la mer.",
                    },
                    [Mood.Paix] = new[]
                    {
                        "L'eau est calme entre nous. J'y vois se refléter vos étoiles. Que cherchez-vous ?",
                        "Le silence de vos canons est une musique. Puisse-t-elle durer plus longtemps que l'écume.",
                    },
                    [Mood.Trahi] = new[]
                    {
                        "Vos promesses sonnent creux comme un coquillage vide. Nous ne vous croyons plus.",
                        "La mer se souvient de chaque lame plantée dans le dos. Il faudra bien des marées, ou bien des présents.",
                    },
                    [Mood.Haine] = new[]
                    {
                        "Votre esprit a le goût du sang et de la cendre. L'abîme connaît déjà votre nom.",
                        "J'entends encore les nôtres se noyer dans le vide. La vague qui vient sera pour vous.",
                    },
                    [Mood.Neutre] = new[]
                    {
                        "Une eau neuve rejoint la nôtre. Dites-nous vers où coule votre courant.",
                        "Nous vous découvrons à peine. Vos mondes ont des reflets inconnus.",
                    },
                    [Mood.GuerreFroide] = new[]
                    {
                        "Des remous troublent l'eau entre nous. Vos pensées hésitent... Parlez avant l'orage.",
                        "Nos voiles rôdent près de vos mondes endormis. Le courant pourrait encore tourner.",
                    },
                },
                Reactions = new()
                {
                    [DiploEvent.Accepte] = "Je sens deux courants se rejoindre. Que nul vent ne vienne défaire ce lien.",
                    [DiploEvent.Refuse] = "Vos mots sont beaux, mais l'eau reste trouble entre nous. Laissez-la reposer.",
                    [DiploEvent.Cadeau] = "Une perle déposée sur notre rivage... La mer n'oublie jamais ce qu'on lui offre.",
                    [DiploEvent.GuerreDeclaree] = "J'avais rêvé de cet instant, et j'espérais me tromper. Voici venir la tempête.",
                    [DiploEvent.PropositionRefusee] = "La vague se brise, puis se retire. Elle reviendra peut-être, un autre soir.",
                },
            },

            // Conscience unique : toujours « nous », jamais « je » ; la faim, la ponte, le nid. Vouvoiement.
            ["vex"] = new Voice
            {
                Name = "Zirrith", Title = "Bouche de l'essaim",
                Greetings = new()
                {
                    [Mood.Vaincu] = new[]
                    {
                        "Nous étions des milliards. Nous sommes... peu. Nous sommes... Nous...",
                        "Nos nids sont froids. Nous n'entendons plus nos voix. Est-ce cela, la solitude ?",
                    },
                    [Mood.OffrePaix] = new[]
                    {
                        "Vous dévorer nous coûte trop de corps. Nous proposons la paix. Nous irons manger ailleurs.",
                        "Nous avons pensé, tous à la fois. Nous voulons la paix. Votre chair attendra.",
                    },
                    [Mood.OffreCommerce] = new[]
                    {
                        "Nos couvées grandissent, nous avons faim. Nourrissez-nous, nous paierons : faisons du commerce.",
                        "Nous produisons trop, vous aussi. Un accord commercial nourrira votre nid et le nôtre.",
                    },
                    [Mood.OffreAlliance] = new[]
                    {
                        "Nous avons goûté vos pensées. Elles sont bonnes. Une alliance : votre nid près de notre nid.",
                        "Nous ne disons jamais « vous et nous ». Avec une alliance, nous pourrions l'apprendre.",
                    },
                    [Mood.Allie] = new[]
                    {
                        "Nous vous reconnaissons. Aucun de nos milliards ne vous mordra. C'est rare. C'est agréable.",
                        "Nos yeux sont vos yeux. Nous en avons beaucoup. Que devons-nous regarder ?",
                    },
                    [Mood.PaixCommerce] = new[]
                    {
                        "Vos cargos nourrissent nos larves. Nous avons cessé de manger les équipages. Presque.",
                        "Vos marchandises sont savoureuses. Même les caisses. Nous en voulons d'autres.",
                    },
                    [Mood.Paix] = new[]
                    {
                        "Nous avons promis de ne pas vous manger. Nous nous en souvenons tous, à chaque instant.",
                        "L'essaim contourne vos mondes. Ils sentent bon, pourtant. Que voulez-vous de nous ?",
                    },
                    [Mood.Trahi] = new[]
                    {
                        "Nous vous avions ouvert le nid. Des milliards de mémoires gardent votre trahison.",
                        "L'essaim ne croit plus vos mots. Nourrissez-nous d'abord. Longtemps.",
                    },
                    [Mood.Haine] = new[]
                    {
                        "Vous avez écrasé nos couvées. Nous sommes des milliards à vous haïr d'une seule haine.",
                        "Nous viendrons. Nous couvrirons vos soleils. Il ne restera de vous que des coquilles vides.",
                    },
                    [Mood.Neutre] = new[]
                    {
                        "Nouvelle voix. Nous goûtons l'air autour de vous. Pas encore ennemis. Pas encore.",
                        "L'essaim attend. Il décide si vous serez une alliance ou une proie.",
                    },
                    [Mood.GuerreFroide] = new[]
                    {
                        "Nous vous observons. Vos mondes sont tièdes, humides, fertiles. Nous avons faim.",
                        "Une seule voix nous parle. Où sont toutes les autres ? Nous viendrons voir.",
                    },
                },
                Reactions = new()
                {
                    [DiploEvent.Accepte] = "Une seule pensée, des milliards de mémoires. Nous respecterons cet accord.",
                    [DiploEvent.Refuse] = "Nous répondons d'une seule voix : non. Pour nous, vous restez une proie.",
                    [DiploEvent.Cadeau] = "Vous nous nourrissez ? Étrange proie. Nous vous mangerons en dernier.",
                    [DiploEvent.GuerreDeclaree] = "Vous quittez le nid ? Alors vous redevenez nourriture. L'essaim s'envole.",
                    [DiploEvent.PropositionRefusee] = "Vous refusez l'essaim. Nous ne comprenons pas. Nous nous en souviendrons tous.",
                },
            },

            // Colosses de roche : phrases très courtes et lourdes, le temps se compte en siècles. Tutoiement.
            ["orrhun"] = new Voice
            {
                Name = "Dhorgrum", Title = "Mémoire des mille strates",
                Greetings = new()
                {
                    [Mood.Vaincu] = new[]
                    {
                        "La montagne... est tombée. Nous redevenons poussière. La poussière est patiente.",
                        "Fini. Le roc est brisé. Marche doucement. Tu marches sur nous.",
                    },
                    [Mood.OffrePaix] = new[]
                    {
                        "Trop de bruit. Trop de cendres. Faisons la paix. La pierre veut dormir.",
                        "J'ai réfléchi. Longtemps. La paix est bonne. La veux-tu aussi ?",
                    },
                    [Mood.OffreCommerce] = new[]
                    {
                        "Nous avons du minerai. Tu as des vaisseaux. Le commerce est juste. Réponds. Sans hâte.",
                        "Un accord commercial. Pierre contre pierre. Poids contre poids. C'est équitable.",
                    },
                    [Mood.OffreAlliance] = new[]
                    {
                        "Deux rocs. Une seule muraille. Je propose une alliance. Elle durera mille ans.",
                        "Ton peuple vit peu. Mais il est solide. Alliance. Je ne dis pas ce mot souvent.",
                    },
                    [Mood.Allie] = new[]
                    {
                        "Le roc te porte. Appuie-toi. Il ne bougera pas.",
                        "Ton mur est mon mur. Qu'ils viennent. Ils se briseront.",
                    },
                    [Mood.PaixCommerce] = new[]
                    {
                        "Tes cargos viennent. Repartent. Reviennent. Comme les saisons. C'est bien.",
                        "Le minerai coule. L'argent aussi. Lentement. Tout ce qui est bon est lent.",
                    },
                    [Mood.Paix] = new[]
                    {
                        "Tu es là. Moi aussi. Personne ne tire. Bonne journée. Bon siècle.",
                        "La pierre est calme. Ne la réveille pas. Que veux-tu ?",
                    },
                    [Mood.Trahi] = new[]
                    {
                        "Tu as brisé ta parole. La pierre brisée ne se recolle pas. Reviens dans un siècle.",
                        "Trahison. Le mot est gravé. Il faudra beaucoup d'or pour polir cette roche.",
                    },
                    [Mood.Haine] = new[]
                    {
                        "Tu as fendu nos montagnes. La pierre n'oublie pas. La pierre écrase.",
                        "Nous sommes lents. Pas aveugles. L'avalanche est partie. Tu es en bas.",
                    },
                    [Mood.Neutre] = new[]
                    {
                        "Toi. Nouveau. Nous ne sommes ni amis ni ennemis. Cela peut durer mille ans.",
                        "Nous t'écoutons. Lentement. La pierre n'a pas encore choisi.",
                    },
                    [Mood.GuerreFroide] = new[]
                    {
                        "Nous sommes en guerre. Je crois. Depuis hier ? Depuis un siècle ? Parle.",
                        "Nos murs sont hauts. Tes vaisseaux sont petits. Réfléchis. Nous avons le temps.",
                    },
                },
                Reactions = new()
                {
                    [DiploEvent.Accepte] = "C'est gravé. Dans la pierre. Cela ne s'efface pas.",
                    [DiploEvent.Refuse] = "Non. Trop tôt. Reviens plus tard. Cent ans. Ou moins.",
                    [DiploEvent.Cadeau] = "Tu donnes. C'est lourd. C'est bien. Je m'en souviendrai longtemps.",
                    [DiploEvent.GuerreDeclaree] = "Tu réveilles la montagne. Mauvaise idée. Elle se lève. Elle vient.",
                    [DiploEvent.PropositionRefusee] = "Tu dis non. Soit. J'attendrai. Je sais attendre.",
                },
            },

            // Énergie pure : énigmes, paradoxes, temps mélangés. Tutoiement.
            ["nysseen"] = new Voice
            {
                Name = "Éolyss", Title = "Lueur sans origine",
                Greetings = new()
                {
                    [Mood.Vaincu] = new[]
                    {
                        "Tu nous as éteints, dis-tu. Alors, qui donc te parle en ce moment ?",
                        "Une flamme soufflée ne meurt pas, elle change de question. Cherche-nous dans le noir.",
                    },
                    [Mood.OffrePaix] = new[]
                    {
                        "Qu'est-ce qui grandit quand nul n'y touche ? La paix. Nous t'en offrons une graine.",
                        "Cette guerre est déjà finie, tu l'ignores encore. Veux-tu que nous appelions cela la paix ?",
                    },
                    [Mood.OffreCommerce] = new[]
                    {
                        "Donne ce qui ne te manquera pas, reçois ce que tu ne cherchais pas. Nommons cela le commerce.",
                        "Un accord commercial, oui. Ce que nous y gagnons ? Voilà une bien meilleure question.",
                    },
                    [Mood.OffreAlliance] = new[]
                    {
                        "Deux ombres, une seule lumière : devine qui la porte. Une alliance te donnerait la réponse.",
                        "Une place t'attend dans le motif. Elle porte un nom : alliance. La prends-tu ?",
                    },
                    [Mood.Allie] = new[]
                    {
                        "Tu vois par nos yeux, désormais. Ne t'effraie pas de ce qui te regarde en retour.",
                        "Nous étions à tes côtés avant ton appel. Et après. Surtout après.",
                    },
                    [Mood.PaixCommerce] = new[]
                    {
                        "Tes cargos reviennent plus légers, ou est-ce toi qui pèses moins ? Les comptes sont justes.",
                        "Tu achètes nos lueurs. Sais-tu seulement ce qu'elles éclairent ? Tant mieux.",
                    },
                    [Mood.Paix] = new[]
                    {
                        "Nous ne sommes pas tes ennemis. Nous n'avons pas dit ce que nous étions.",
                        "Tu viens poser une question. La réponse est oui, mais ce n'est pas la bonne question.",
                    },
                    [Mood.Trahi] = new[]
                    {
                        "Tu as juré, et ton ombre riait déjà. Pourquoi croirions-nous la prochaine lumière ?",
                        "Ta promesse est une étoile morte : elle brille encore, mais il n'y a plus rien derrière.",
                    },
                    [Mood.Haine] = new[]
                    {
                        "Compte tes étoiles ce soir. Compte-les demain. Laquelle manquera la première ?",
                        "Tu as blessé la lumière. Elle sait maintenant où tu dors, et elle ne dort jamais.",
                    },
                    [Mood.Neutre] = new[]
                    {
                        "Ni guerre ni paix. Un seuil, une porte entrouverte. Que mettras-tu dedans ?",
                        "Nous ne te connaissons pas. Toi non plus. C'est un bon début.",
                    },
                    [Mood.GuerreFroide] = new[]
                    {
                        "Nos flottes sont ici. Ou là. Ou derrière toi. Laquelle de ces phrases est un mensonge ?",
                        "Sommes-nous en guerre ? C'est le nom du masque. Dessous, il y en a un autre.",
                    },
                },
                Reactions = new()
                {
                    [DiploEvent.Accepte] = "Le fil est noué. Ne demande pas qui tient l'autre bout.",
                    [DiploEvent.Refuse] = "La porte existe, la clé aussi. Mais tu frappes au mur. Reviens autrement.",
                    [DiploEvent.Cadeau] = "Tu donnes sans savoir à qui. C'est ainsi que commencent les choses vraies.",
                    [DiploEvent.GuerreDeclaree] = "Ah. C'est donc aujourd'hui. Nous avions gardé ta place dans l'obscurité.",
                    [DiploEvent.PropositionRefusee] = "Tu as dit non à la question. Pas à la réponse. Nous patientons.",
                },
            },

            // Machines froides : rapports, pourcentages, protocoles. Vouvoiement.
            ["synthari"] = new Voice
            {
                Name = "Axiome-7", Title = "Unité centrale de décision",
                Greetings = new()
                {
                    [Mood.Vaincu] = new[]
                    {
                        "Unités actives : 0. Erreur de calcul : 1. Cette erreur était vous. Arrêt du système.",
                        "Mondes contrôlés : 0. Probabilité de reprise : 0,0 %. Fin de transmission.",
                    },
                    [Mood.OffrePaix] = new[]
                    {
                        "Rendement du conflit : -38 %. Solution optimale : la paix. Confirmez dans le délai imparti.",
                        "Pertes futures évitées par la paix : 73,4 %. Proposition transmise. Attente de votre réponse.",
                    },
                    [Mood.OffreCommerce] = new[]
                    {
                        "Accord commercial proposé. Bénéficiaires : 2. Motifs de refus rationnels : 0.",
                        "Efficacité de vos échanges : 41 %. Un accord commercial corrige ce défaut. Validez.",
                    },
                    [Mood.OffreAlliance] = new[]
                    {
                        "Compatibilité : 91,2 %. Valeur inattendue pour des organiques. Alliance proposée. Validez.",
                        "Futurs simulés : 10 000. Meilleur résultat : une alliance avec vous. Vérifications : 2.",
                    },
                    [Mood.Allie] = new[]
                    {
                        "Alliance confirmée. Radars synchronisés à 100 %. La correction de votre peuple est annulée.",
                        "Anomalie détectée : votre alliance améliore nos résultats de 12 %. Anomalie conservée.",
                    },
                    [Mood.PaixCommerce] = new[]
                    {
                        "Flux commerciaux : stables. Revenus : en hausse. Utilité de votre peuple : confirmée.",
                        "Livraisons conformes : 99,8 %. Les 0,2 % restants sont imputés à la vie organique.",
                    },
                    [Mood.Paix] = new[]
                    {
                        "Hostilités : 0. Surveillance : active. Formulez votre requête en moins de 100 mots.",
                        "Paix en vigueur. Votre élimination est reportée. Réévaluation toutes les 0,5 seconde.",
                    },
                    [Mood.Trahi] = new[]
                    {
                        "Fiabilité de votre parole : 0,0 %. Traités refusés. Seuls les virements sont acceptés.",
                        "Trahison archivée en 4 096 copies. Confiance : nulle. Délai de réévaluation : très long.",
                    },
                    [Mood.Haine] = new[]
                    {
                        "Menace : niveau 10 sur 10. Réponse : effacement. Probabilité de votre survie : 3,1 %.",
                        "Vous êtes l'erreur numéro 1. Correction planifiée. Temps alloué à la négociation : 0.",
                    },
                    [Mood.Neutre] = new[]
                    {
                        "Contact établi. Statut : neutre. Évaluation de votre utilité en cours.",
                        "Aucun conflit, aucun accord. Toute proposition sera analysée.",
                    },
                    [Mood.GuerreFroide] = new[]
                    {
                        "Conflit en cours. Émotions associées : 0. Vos mondes sont en file de traitement.",
                        "Communication organique reçue. Intérêt : 14 %. Temps accordé : 30 secondes.",
                    },
                },
                Reactions = new()
                {
                    [DiploEvent.Accepte] = "Accord enregistré. Copies : 4 096. Toute violation sera détectée en 0,02 seconde.",
                    [DiploEvent.Refuse] = "Requête rejetée. Motif : confiance insuffisante. Améliorez cette valeur et recommencez.",
                    [DiploEvent.Cadeau] = "Fonds reçus. Contrepartie demandée : 0. Comportement illogique. Opinion ajustée à la hausse.",
                    [DiploEvent.GuerreDeclaree] = "Rupture constatée. Probabilité prévue : 64 %. Contre-mesures lancées il y a 2 secondes.",
                    [DiploEvent.PropositionRefusee] = "Refus enregistré. Décision sous-optimale. Calcul d'une solution sans vous : 1 %... 2 %...",
                },
            },
        };

        /// <summary>Repli pour une race sans texte : réponses neutres.</summary>
        static readonly Voice Unknown = new()
        {
            Name = "Émissaire", Title = "Porte-parole de son peuple",
            Greetings = new()
            {
                [Mood.Vaincu] = new[] { "Notre peuple n'a plus de monde. Il n'y a plus rien à négocier." },
                [Mood.OffrePaix] = new[] { "Notre peuple vous propose la paix. Acceptez-vous ?" },
                [Mood.OffreCommerce] = new[] { "Notre peuple vous propose un accord commercial. Acceptez-vous ?" },
                [Mood.OffreAlliance] = new[] { "Notre peuple vous propose une alliance. Acceptez-vous ?" },
                [Mood.Allie] = new[] { "Notre alliance est solide. Que pouvons-nous pour vous ?" },
                [Mood.PaixCommerce] = new[] { "Nos échanges se portent bien. Que désirez-vous ?" },
                [Mood.Paix] = new[] { "Nos peuples sont en paix. Que désirez-vous ?" },
                [Mood.Trahi] = new[] { "Vous nous avez trahis. Nous ne croyons plus à vos promesses." },
                [Mood.Haine] = new[] { "Nous n'oublierons pas vos actes. Cette guerre ira jusqu'au bout." },
                [Mood.Neutre] = new[] { "Nous venons de nous rencontrer. Qu'avez-vous à dire ?" },
                [Mood.GuerreFroide] = new[] { "Nos peuples sont en guerre. Qu'avez-vous à dire ?" },
            },
            Reactions = new()
            {
                [DiploEvent.Accepte] = "Nous acceptons. Cet accord sera respecté.",
                [DiploEvent.Refuse] = "Nous refusons. La confiance manque encore entre nos peuples.",
                [DiploEvent.Cadeau] = "Nous acceptons ce présent avec gratitude.",
                [DiploEvent.GuerreDeclaree] = "Ce sera donc la guerre. Vous l'aurez voulu.",
                [DiploEvent.PropositionRefusee] = "Nous prenons acte de votre refus.",
            },
        };
    }
}

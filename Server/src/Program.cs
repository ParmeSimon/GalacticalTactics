using System.Globalization;
using GalacticTactics.Core;
using GalacticTactics.Server;

// Serveur des parties en ligne de Galactical Tactics.
// Réglages (variables d'environnement) :
//   PORT                  port d'écoute (8080)
//   GT_DB                 fichier de la base (data/galactical.db)
//   GT_DEV=1              accepte les jetons « dev:nom » (tests sans Unity) — jamais en production
//   GT_FAKES=1/0          faux classement et faux salons à rejoindre (par défaut : comme GT_DEV)
//   GT_APPLE_BUNDLE_ID    identifiant de l'app iOS (com.galacticaltactics.game par défaut) : refuse les jetons Apple d'autres apps
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
var dbPath = Environment.GetEnvironmentVariable("GT_DB") ?? Path.Combine("data", "galactical.db");
bool dev = Environment.GetEnvironmentVariable("GT_DEV") == "1";

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
builder.Logging.SetMinimumLevel(LogLevel.Warning);
var app = builder.Build();

var db = new Database(dbPath);
var auth = new Auth(dev, Environment.GetEnvironmentVariable("GT_APPLE_BUNDLE_ID") ?? "com.galacticaltactics.game", db);
var hub = new Hub(db);
// Données de test : faux classement et faux salons (actifs par défaut en mode développement).
bool fakes = (Environment.GetEnvironmentVariable("GT_FAKES") ?? (dev ? "1" : "0")) == "1";
hub.Fakes = fakes;
if (fakes) Fakes.Seed(db);
else if (db.RemoveFakes(Fakes.Prefix) > 0) Console.WriteLine("Faux commandants retirés du classement.");
var stop = app.Lifetime.ApplicationStopping;
var loop = new Thread(() => hub.Run(stop)) { Name = "Boucle de jeu", IsBackground = true };
app.Lifetime.ApplicationStarted.Register(loop.Start); // pas de boucle si le port est déjà pris
app.Lifetime.ApplicationStopped.Register(() => { if (loop.IsAlive) loop.Join(TimeSpan.FromSeconds(10)); }); // dernière sauvegarde

app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });

app.MapGet("/", () => Results.Text($"Galactical Tactics — serveur en ligne (protocole {Protocol.Version})."));
app.MapGet("/health", () => Results.Ok(new { ok = true, rooms = hub.Rooms.Count }));
app.MapGet("/leaderboard", () => Results.Text(Json.Write(new NetMessage { t = Protocol.Board, board = db.Top(100) }), "application/json"));

app.Map("/ws", async context =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }
    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    await new Connection(socket, hub, auth, db).Run(stop);
});

Console.WriteLine($"Serveur prêt sur le port {port}{(dev ? " (mode développement : jetons dev acceptés)" : "")}.");
app.Run();

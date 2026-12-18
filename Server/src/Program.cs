using System.Globalization;
using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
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
builder.WebHost.ConfigureKestrel(k =>
{
    k.AddServerHeader = false;
    k.Limits.MaxConcurrentConnections = Guard.MaxConnections + 100;
    k.Limits.MaxConcurrentUpgradedConnections = Guard.MaxConnections;
    k.Limits.MaxRequestBodySize = 64 * 1024;
    k.Limits.KeepAliveTimeout = TimeSpan.FromMinutes(1);
    k.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(10);
});
// Derrière Caddy (seul à être exposé sur Internet) : l'adresse du joueur est celle que Caddy ajoute à X-Forwarded-For.
// On ne la croit que venant d'un réseau privé (le réseau Docker), et seulement la dernière ajoutée.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor;
    o.ForwardLimit = 1;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
    foreach (var net in new[] { "127.0.0.0/8", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "::1/128" })
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(net));
});
builder.Logging.SetMinimumLevel(LogLevel.Warning);
var app = builder.Build();
app.UseForwardedHeaders();

var db = new Database(dbPath);
db.Protect();
var guard = new Guard();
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
    var address = context.Connection.RemoteIpAddress?.ToString() ?? "?";
    if (!guard.TryEnter(address))
    {
        context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        return;
    }
    try
    {
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        await new Connection(socket, hub, auth, db, guard, address).Run(stop);
    }
    finally { guard.Leave(address); }
});

// Une copie de la base par jour (dans le dossier de la base, backups/, 7 jours gardés).
using var backups = new Timer(_ =>
{
    try { if (db.Backup() is { } file) Console.WriteLine($"Sauvegarde de la base : {Path.GetFileName(file)}."); }
    catch (Exception e) { Console.WriteLine($"Sauvegarde de la base impossible : {e.Message}"); }
}, null, TimeSpan.FromMinutes(1), TimeSpan.FromHours(1));

Console.WriteLine($"Serveur prêt sur le port {port}{(dev ? " (mode développement : jetons dev acceptés)" : "")}.");
app.Run();

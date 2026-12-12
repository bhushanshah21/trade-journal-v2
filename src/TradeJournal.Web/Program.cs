using TradeJournal.Web;

var app = WebAppBuilder.Build(args);
await app.RunAsync();

/// <summary>Entry point type, public so tests can host the app.</summary>
public partial class Program
{
}

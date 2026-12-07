using Sentra.AppHost;

var builder = DistributedApplication.CreateBuilder(args);

// ADR 0024: an Entra ID directory only if the AppHost's SignIn settings name one; without it the APIs run without sign-in.
var signIn = SentraSignIn.From(builder.Configuration);

// ADR 0027: containers on the developer's machine; Azure resources when published for azd.
ISentraBackbone backbone = builder.ExecutionContext.IsPublishMode
    ? AzureBackbone.Add(builder, signIn)
    : LocalBackbone.Add(builder);

var ingestion = backbone.OpenToCallers(backbone.Wire(
    builder.AddDotnetProject("ingestion", "../Ingestion/Sentra.Ingestion/Sentra.Ingestion.csproj").WithHttpEndpoint()))
    .WithSignIn(signIn);

// The Pipeline Worker listens to Kafka; its HTTP endpoint serves an operator its own dead letters (ADR 0026).
backbone.Wire(builder.AddDotnetProject("pipeline", "../Incidents/Sentra.Incidents.Host/Sentra.Incidents.Host.csproj").WithHttpEndpoint())
    .WithSignIn(signIn);

// The Response Worker listens to Kafka; its HTTP endpoint serves an operator its own dead letters (ADR 0026).
backbone.Wire(builder.AddDotnetProject("response", "../Response/Sentra.Response.Host/Sentra.Response.Host.csproj").WithHttpEndpoint())
    .WithSignIn(signIn);

// The Projection Worker listens to Kafka; its HTTP endpoint answers health probes only. The Analyst API serves what it builds (ADR 0022).
backbone.Wire(builder.AddDotnetProject("projections", "../Projections/Sentra.Projections.Host/Sentra.Projections.Host.csproj").WithHttpEndpoint());

var analyst = backbone.OpenToCallers(backbone.Wire(
    builder.AddDotnetProject("analyst", "../Analyst/Sentra.Analyst.Host/Sentra.Analyst.Host.csproj").WithHttpEndpoint()))
    .WithSignIn(signIn);

// The web app's dev server passes the browser's calls on to the two APIs, whose addresses it gets from here. It is a
// developer tool: a deployed web app is built to static files and served on its own (ADR 0027).
if (builder.ExecutionContext.IsRunMode)
{
    builder.AddViteApp("web", "../Sentra.Web")
        .WithReference(ingestion)
        .WithReference(analyst)
        .WaitFor(ingestion)
        .WaitFor(analyst)
        .WithWebSignIn(signIn);
}

await builder.Build().RunAsync();

// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Reflection;
using ScHost.Commands;
using Spectre.Console.Cli;

var app = new CommandApp();

app.Configure(config =>
{
	config.SetApplicationName("schost");
	// The version it was packed with, without the commit the build adds to it.
	config.SetApplicationVersion(Assembly.GetExecutingAssembly()
		.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0]);

	config.AddCommand<InitCommand>("init")
		.WithDescription("Initialize schost.json for a project")
		.WithExample("init")
		.WithExample("init", "MyApp/MyApp.csproj");

	config.AddCommand<RunCommand>("run")
		.WithDescription("Build and launch the app in a configured terminal")
		.WithExample("run")
		.WithExample("run", "--no-build")
		.WithExample("run", "--inline");

	config.AddCommand<PackCommand>("pack")
		.WithDescription("Package the app for distribution")
		.WithExample("pack")
		.WithExample("pack", "--installer")
		.WithExample("pack", "-r", "win-x64");

	config.AddCommand<InstallCommand>("install")
		.WithDescription("Register/unregister terminal profile")
		.WithExample("install", "--exe", "path/to/app.exe")
		.WithExample("install", "--uninstall");
});

return app.Run(args);

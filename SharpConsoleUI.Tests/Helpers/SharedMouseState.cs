// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using Xunit;

namespace SharpConsoleUI.Tests.Helpers
{
	/// <summary>
	/// The tests of the mouse decoder that keeps its state in static fields. They run alone: another
	/// test that resets the decoder stops the button one of them is holding.
	/// </summary>
	[CollectionDefinition(Name, DisableParallelization = true)]
	public class SharedMouseState
	{
		public const string Name = "shared mouse state";
	}
}

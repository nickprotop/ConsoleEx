// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using SharpConsoleUI.Controls;
using Xunit;

namespace SharpConsoleUI.Tests.Controls;

/// <summary>An application often keeps one list of lines, adds to it and sets it again.</summary>
public class MarkupSetContentTests
{
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ALineAddedToTheSameList_IsShown(bool givenToTheConstructor)
	{
		var lines = new List<string> { "one" };
		var markup = givenToTheConstructor ? new MarkupControl(lines) : new MarkupControl(new List<string>());
		markup.SetContent(lines);

		lines.Add("two");
		int changes = 0;
		markup.PropertyChanged += (_, _) => changes++;
		markup.SetContent(lines);

		Assert.Equal("one\ntwo", markup.Text);
		Assert.Equal(1, changes);
	}
}

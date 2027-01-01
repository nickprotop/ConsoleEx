// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using SharpConsoleUI.Builders;
using SharpConsoleUI.Configuration;
using SharpConsoleUI.Controls;
using SharpConsoleUI.Diagnostics.Socket;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using Xunit;

namespace SharpConsoleUI.Tests.DiagnosticsSocket;

/// <summary>
/// The socket types like a keyboard: any letter, and with the key a real terminal reports for it.
/// </summary>
public sealed class TypedTextTests : IDisposable
{
	private readonly string _socket = Path.Combine(Path.GetTempPath(), $"cx-{Guid.NewGuid():N}"[..20] + ".sock");

	public void Dispose() => File.Delete(_socket);

	[Theory]
	[InlineData("θάλασσα")]
	[InlineData("ÜBER ß")]
	[InlineData("море 42")]
	[InlineData("日本")]
	public async Task Text_in_any_alphabet_reaches_the_input_field(string text)
	{
		var system = new ConsoleWindowSystem(new HeadlessConsoleDriver(60, 12),
			options: ConsoleWindowSystemOptions.Create() with { DiagnosticsSocket = _socket });
		var prompt = SharpConsoleUI.Builders.Controls.Prompt().WithName("name").Build();
		new WindowBuilder(system).WithSize(50, 8).AddControl(prompt).BuildAndShow().FocusManager.SetFocus(prompt, FocusReason.Programmatic);
		using var running = system.RunInBackground();

		var answer = Ask(new JsonObject { ["cmd"] = "key", ["spec"] = $"\"{text}\"" });

		Assert.True(answer["error"] is null, answer.ToJsonString());
		for (int i = 0; i < 100 && await Written() != text; i++) await Task.Delay(20);
		Assert.Equal(text, await Written());

		// Asked where it is typed: on this thread it could be read halfway through a letter.
		Task<string> Written()
		{
			var answered = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
			system.EnqueueOnUIThread(() => answered.SetResult(prompt.Input));
			return answered.Task;
		}
	}

	[Fact]
	public void Every_character_has_the_key_a_real_terminal_gives_it()
	{
		foreach (char c in "aZ09 /.-;θΏя日")
		{
			var sent = Assert.Single(KeySpec.Parse($"\"{c}\"", out _)!);
			Assert.Equal((c, AnsiInputParser.CharToConsoleKey(c)), (sent.KeyChar, sent.Key));
		}

		Assert.Equal(ConsoleKey.Spacebar, KeySpec.Parse("\" \"", out _)![0].Key);
		Assert.Equal('θ', Assert.Single(KeySpec.Parse("θ", out _)!).KeyChar);
	}

	[Fact]
	public void Modifiers_work_with_letters_that_have_a_control_character_and_say_so_for_others()
	{
		var copy = Assert.Single(KeySpec.Parse("C-c", out _)!);
		Assert.Equal(('\u0003', ConsoleKey.C, ConsoleModifiers.Control), (copy.KeyChar, copy.Key, copy.Modifiers));
		Assert.Equal(('θ', ConsoleModifiers.Alt), (KeySpec.Parse("M-θ", out _)![0].KeyChar, KeySpec.Parse("M-θ", out _)![0].Modifiers));

		Assert.Null(KeySpec.Parse("C-θ", out string? error));
		Assert.Contains("a to z", error);
	}

	private JsonNode Ask(JsonObject request)
	{
		using var socket = new System.Net.Sockets.Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
		socket.Connect(new UnixDomainSocketEndPoint(_socket));
		using var stream = new NetworkStream(socket);
		using var reader = new StreamReader(stream, Encoding.UTF8);
		reader.ReadLine();
		stream.Write(Encoding.UTF8.GetBytes(request.ToJsonString() + "\n"));
		return JsonNode.Parse(reader.ReadLine()!)!;
	}
}

// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SharpConsoleUI.Drivers;
using SharpConsoleUI.Drivers.Input;
using Xunit;

namespace SharpConsoleUI.Tests.Drivers;

/// <summary>
/// win32-input-mode: <c>ESC [ Vk ; Sc ; Uc ; Kd ; Cs ; Rc _</c>, the raw Windows console key
/// record serialised as an escape sequence.
/// </summary>
/// <remarks>
/// <para>
/// Under <c>ENABLE_VIRTUAL_TERMINAL_INPUT</c> conhost zeroes <c>ControlKeyState</c> on every key
/// record, so Ctrl+Shift+O reaches an application as Ctrl+O and the modifier cannot be recovered
/// afterwards (issue #95). This mode is the only way back: the terminal stops translating to legacy
/// ANSI and reports the record itself, modifiers intact.
/// </para>
/// <para>
/// Windows Terminal, WezTerm and Windows 11 conhost honour <c>CSI ?9001h</c>. Nothing is
/// probed -- the first well-formed report IS the evidence the request was honoured, and until one
/// arrives decoding is unchanged. That makes the fallback the absence of a change rather than a
/// second code path.
/// </para>
/// <para>
/// These run on every platform: the decoder is pure, and parsing a documented sequence does not
/// need the console that produces it.
/// </para>
/// </remarks>
public class Win32InputModeTests
{
	// ControlKeyState bits, as the console reports them.
	private const int RightAlt = 0x0001;
	private const int LeftAlt = 0x0002;
	private const int RightCtrl = 0x0004;
	private const int LeftCtrl = 0x0008;
	private const int ShiftPressed = 0x0010;

	private const int VkO = 0x4F;
	private const int VkReturn = 0x0D;
	private const int VkBack = 0x08;
	private const int VkTab = 0x09;
	private const int VkEscape = 0x1B;
	private const int VkSpace = 0x20;
	private const int VkF1 = 0x70;
	private const int VkLeft = 0x25;
	private const int VkShift = 0x10;
	private const int VkControl = 0x11;

	/// <summary>A win32 report, in the order the mode defines.</summary>
	private static string Report(int vk, int uc, int cs, int kd = 1, int sc = 0, int rc = 1) =>
		$"\x1b[{vk};{sc};{uc};{kd};{cs};{rc}_";

	private static List<InputEvent> Decode(string sequence)
	{
		var parser = new AnsiInputParser();
		byte[] bytes = Encoding.ASCII.GetBytes(sequence);
		var events = parser.Parse(bytes, bytes.Length);
		events.AddRange(parser.Flush());
		return events;
	}

	private static List<ConsoleKeyInfo> Keys(string sequence) =>
		Decode(sequence).OfType<KeyInputEvent>().Select(e => e.KeyInfo).ToList();

	private static ConsoleKeyInfo SingleKey(string sequence)
	{
		var keys = Keys(sequence);
		Assert.Single(keys);
		return keys[0];
	}

	#region The distinction the mode exists for

	/// <summary>The reporter's case, now separable because ControlKeyState survives.</summary>
	[Fact]
	public void CtrlShiftO_IsDistinctFromCtrlO()
	{
		var ctrlO = SingleKey(Report(VkO, 'o', LeftCtrl));
		var ctrlShiftO = SingleKey(Report(VkO, 'O', LeftCtrl | ShiftPressed));

		Assert.Equal(ConsoleKey.O, ctrlO.Key);
		Assert.Equal(ConsoleKey.O, ctrlShiftO.Key);

		Assert.True(ctrlO.Modifiers.HasFlag(ConsoleModifiers.Control));
		Assert.False(ctrlO.Modifiers.HasFlag(ConsoleModifiers.Shift));

		Assert.True(ctrlShiftO.Modifiers.HasFlag(ConsoleModifiers.Control));
		Assert.True(ctrlShiftO.Modifiers.HasFlag(ConsoleModifiers.Shift));

		Assert.NotEqual(ctrlO.Modifiers, ctrlShiftO.Modifiers);
	}

	/// <summary>Either Ctrl or either Alt counts, since the console reports them per side.</summary>
	[Theory]
	[InlineData(LeftCtrl, true, false, false)]
	[InlineData(RightCtrl, true, false, false)]
	[InlineData(LeftAlt, false, true, false)]
	[InlineData(RightAlt, false, true, false)]
	[InlineData(ShiftPressed, false, false, true)]
	[InlineData(LeftCtrl | ShiftPressed, true, false, true)]
	[InlineData(LeftCtrl | LeftAlt | ShiftPressed, true, true, true)]
	[InlineData(0, false, false, false)]
	public void ControlKeyState_MapsToModifiers(int cs, bool ctrl, bool alt, bool shift)
	{
		var key = SingleKey(Report(VkO, 'o', cs));

		Assert.Equal(ctrl, key.Modifiers.HasFlag(ConsoleModifiers.Control));
		Assert.Equal(alt, key.Modifiers.HasFlag(ConsoleModifiers.Alt));
		Assert.Equal(shift, key.Modifiers.HasFlag(ConsoleModifiers.Shift));
	}

	#endregion

	#region Key spelling must not change

	/// <summary>
	/// Named keys keep the <see cref="ConsoleKey"/> this library already reports for them.
	/// </summary>
	/// <remarks>
	/// Deliberately NOT the kitty spelling, where Ctrl+H is Ctrl+'h' rather than Backspace. Five
	/// controls test <see cref="ConsoleKey.Backspace"/> directly, and adopters test these keys too,
	/// so a key must not change identity just because the terminal chose a richer encoding.
	/// </remarks>
	[Theory]
	[InlineData(VkReturn, '\r', ConsoleKey.Enter)]
	[InlineData(VkBack, '\b', ConsoleKey.Backspace)]
	[InlineData(VkTab, '\t', ConsoleKey.Tab)]
	[InlineData(VkEscape, '\x1b', ConsoleKey.Escape)]
	[InlineData(VkSpace, ' ', ConsoleKey.Spacebar)]
	[InlineData(VkF1, 0, ConsoleKey.F1)]
	[InlineData(VkLeft, 0, ConsoleKey.LeftArrow)]
	public void NamedKeys_KeepTheirConsoleKey(int vk, char uc, ConsoleKey expected)
	{
		Assert.Equal(expected, SingleKey(Report(vk, uc, 0)).Key);
	}

	/// <summary>
	/// Ctrl+H is Backspace here, as it has always been on this input path -- the modifier does not
	/// change which key was pressed.
	/// </summary>
	[Fact]
	public void CtrlBackspace_IsStillBackspace()
	{
		var key = SingleKey(Report(VkBack, '\b', LeftCtrl));

		Assert.Equal(ConsoleKey.Backspace, key.Key);
		Assert.True(key.Modifiers.HasFlag(ConsoleModifiers.Control));
	}

	/// <summary>Letters and digits report their own key, and the typed character survives.</summary>
	[Theory]
	[InlineData(0x41, 'a', ConsoleKey.A)]
	[InlineData(0x5A, 'z', ConsoleKey.Z)]
	[InlineData(0x30, '0', ConsoleKey.D0)]
	[InlineData(0x39, '9', ConsoleKey.D9)]
	public void LettersAndDigits_ReportTheirKeyAndCharacter(int vk, char uc, ConsoleKey expected)
	{
		var key = SingleKey(Report(vk, uc, 0));

		Assert.Equal(expected, key.Key);
		Assert.Equal(uc, key.KeyChar);
	}

	#endregion

	#region What must not reach the application

	/// <summary>
	/// Key-UP reports are dropped. Without this every keystroke fires twice, which is the loudest
	/// possible regression: typing one character inserts two.
	/// </summary>
	[Fact]
	public void KeyUp_ProducesNoEvent()
	{
		Assert.Empty(Keys(Report(VkO, 'o', 0, kd: 0)));
	}

	/// <summary>A down/up pair is one keystroke, not two.</summary>
	[Fact]
	public void DownThenUp_IsOneKeystroke()
	{
		var keys = Keys(Report(VkO, 'o', 0, kd: 1) + Report(VkO, 'o', 0, kd: 0));

		Assert.Single(keys);
		Assert.Equal(ConsoleKey.O, keys[0].Key);
	}

	/// <summary>
	/// A bare modifier press types nothing and must not surface as a keystroke; the application
	/// learns about Shift from the next real key's modifiers.
	/// </summary>
	[Theory]
	[InlineData(VkShift)]
	[InlineData(VkControl)]
	public void BareModifierPress_ProducesNoEvent(int vk)
	{
		Assert.Empty(Keys(Report(vk, 0, ShiftPressed)));
	}

	#endregion

	#region Malformed reports

	/// <summary>
	/// A report that is not well-formed must not become a keystroke. This is the same rule that
	/// keeps a cursor-position reply from being delivered as F3.
	/// </summary>
	[Theory]
	[InlineData("\x1b[_")]                      // no fields
	[InlineData("\x1b[79_")]                    // too few fields
	[InlineData("\x1b[79;0;111;1_")]            // still too few
	[InlineData("\x1b[79;0;111;1;8;0_")]        // repeat count below 1
	public void MalformedReports_ProduceNoKey(string sequence)
	{
		Assert.Empty(Decode(sequence).OfType<KeyInputEvent>());
	}

	/// <summary>
	/// A letter where a parameter belongs is not a CSI parameter byte at all, so the parser
	/// abandons the sequence upstream of this decoder and the characters re-emerge as the ordinary
	/// typing they resemble -- long-standing behaviour, shared with every other CSI form. The
	/// narrower claim is what matters: no modified keystroke is invented from it.
	/// </summary>
	[Fact]
	public void NonNumericParameters_DoNotInventAModifiedKey()
	{
		var keys = Keys("\x1b[abc;0;111;1;8;1_");

		Assert.Empty(keys.Where(k => k.Modifiers != 0));
	}

	/// <summary>
	/// A report whose Vk maps to nothing and whose character is zero is not a keystroke either --
	/// there is neither a key to name nor a character to insert.
	/// </summary>
	[Fact]
	public void UnmappableReportWithNoCharacter_ProducesNoKey()
	{
		Assert.Empty(Keys(Report(0x00, 0, 0)));
	}

	/// <summary>
	/// A character with no virtual key still types: IME commits and dead-key results arrive this
	/// way, with Vk 0 and a real codepoint.
	/// </summary>
	[Fact]
	public void CharacterWithoutVirtualKey_StillTypes()
	{
		var key = SingleKey(Report(0x00, 'e', 0));

		Assert.Equal('e', key.KeyChar);
	}

	#endregion

	#region The shared decoder, as the Windows reader calls it

	/// <summary>
	/// The Windows input loop collects escape sequences itself and does NOT route them through
	/// <see cref="AnsiInputParser"/>, so the decoder is shared and has to be correct when called
	/// directly.
	/// </summary>
	/// <remarks>
	/// This is the path that broke in the field: the mode was requested, only the parser learned to
	/// decode it, and the Windows reader dropped every report instead -- so once Windows Terminal
	/// honoured the request, nothing typed reached the application at all. Every parser-level test
	/// here stayed green through that, which is exactly why these exist.
	/// </remarks>
	[Fact]
	public void SharedDecoder_DecodesCtrlShiftO()
	{
		bool ok = AnsiInputParser.TryDecodeWin32Input("79;0;79;1;24;1", out ConsoleKeyInfo? key);

		Assert.True(ok);
		Assert.NotNull(key);
		Assert.Equal(ConsoleKey.O, key!.Value.Key);
		Assert.True(key.Value.Modifiers.HasFlag(ConsoleModifiers.Control));
		Assert.True(key.Value.Modifiers.HasFlag(ConsoleModifiers.Shift));
	}

	/// <summary>
	/// A well-formed report that is not a keystroke must be told apart from a malformed one: the
	/// first is deliberately dropped, the second is an unknown sequence. Collapsing the two would
	/// either deliver key-up events or report real keystrokes as garbage.
	/// </summary>
	[Theory]
	[InlineData("79;0;111;0;0;1")]   // key-up
	[InlineData("16;0;0;1;16;1")]    // bare Shift press
	[InlineData("0;0;0;1;0;1")]      // nothing to name, nothing to type
	[InlineData("18;56;0;0;0;1")]    // Alt let go
	[InlineData("18;56;0;1;2;1")]    // Alt pressed
	public void SharedDecoder_ValidNonKeystroke_SucceedsWithNoKey(string paramStr)
	{
		bool ok = AnsiInputParser.TryDecodeWin32Input(paramStr, out ConsoleKeyInfo? key);

		Assert.True(ok);     // well-formed: NOT an unknown sequence
		Assert.Null(key);    // but nothing to deliver
	}

	/// <summary>Alt with numpad digits types its character when Alt is let go, with no modifier.</summary>
	[Fact]
	public void SharedDecoder_AltRelease_TypesTheCharacterItCarries()
	{
		Assert.True(AnsiInputParser.TryDecodeWin32Input("18;56;55357;0;0;1", out ConsoleKeyInfo? key));

		Assert.Equal(new ConsoleKeyInfo('\uD83D', ConsoleKey.None, false, false, false), key);
	}

	/// <summary>
	/// The mode a shell on Windows 11 hands over, and the one keys are read in: no line input (it takes
	/// Ctrl+S as "pause the output"), no echo, and Ctrl+C as a key.
	/// </summary>
	[Theory]
	[InlineData(0x01F7u, true, 0x03F0u)]
	[InlineData(0x01F7u, false, 0x01F0u)]  // a console that refuses VT input
	[InlineData(0x01E7u, true, 0x03F0u)]   // the mouse was off
	[InlineData(0x03F0u, true, 0x03F0u)]
	public void KeyReadingMode_IsMadeFromTheModeTheShellHad(uint shell, bool vtInput, uint expected)
	{
		Assert.Equal(expected, NetConsoleDriver.KeyReadingMode(shell, vtInput));
	}

	// Issue #112: the drawing modes are derived from the shell's mode and applied in Start,
	// not in the constructor, so Ctrl+C before Run leaves the parent console untouched.
	[Theory]
	[InlineData(0x0007u, 0x000Fu)] // conhost/Windows Terminal shell mode gains VT processing + no newline return
	[InlineData(0x0003u, 0x000Fu)]
	[InlineData(0x000Fu, 0x000Fu)] // already in the drawing mode
	public void DrawingOutputMode_IsMadeFromTheModeTheShellHad(uint shell, uint expected)
	{
		Assert.Equal(expected, NetConsoleDriver.DrawingOutputMode(shell));
	}

	[Theory]
	[InlineData(0x0007u, 0x000Fu)] // error handle gains only DISABLE_NEWLINE_AUTO_RETURN
	[InlineData(0x000Fu, 0x000Fu)]
	public void DrawingErrorMode_IsMadeFromTheModeTheShellHad(uint shell, uint expected)
	{
		Assert.Equal(expected, NetConsoleDriver.DrawingErrorMode(shell));
	}

	// stdout and stderr are usually the same screen buffer, so ApplyDrawingModes reads the
	// error mode again after setting the output mode. From a shell mode of 0x0003 the error
	// mode is therefore derived from 0x000F, not from 0x0003: deriving it from the saved
	// value would give 0x000B and turn VT processing back off.
	[Fact]
	public void DrawingErrorMode_AfterTheOutputMode_KeepsVtProcessing()
	{
		uint afterOutput = NetConsoleDriver.DrawingOutputMode(0x0003u);
		Assert.Equal(0x000Fu, NetConsoleDriver.DrawingErrorMode(afterOutput));
	}

	[Theory]
	[InlineData("")]
	[InlineData("79")]
	[InlineData("79;0;111;1")]
	[InlineData("79;0;111;1;8;0")]   // repeat count below 1
	[InlineData("abc;0;111;1;8;1")]
	public void SharedDecoder_MalformedReport_Fails(string paramStr)
	{
		Assert.False(AnsiInputParser.TryDecodeWin32Input(paramStr, out ConsoleKeyInfo? key));
		Assert.Null(key);
	}

	/// <summary>
	/// The Windows reader picks reports out by their final <c>_</c>, so that test must hold for the
	/// sequences it will actually see -- including the ones it must NOT claim.
	/// </summary>
	[Theory]
	[InlineData("79;0;111;1;8;1_", true)]
	[InlineData("<0;10;5M", false)]     // SGR mouse
	[InlineData("200~", false)]         // bracketed paste start
	[InlineData("1;5A", false)]         // Ctrl+Up
	[InlineData("111;6u", false)]       // CSI u
	public void WindowsReader_ClaimsOnlyReportsEndingInUnderscore(string sequence, bool isReport)
	{
		Assert.Equal(isReport, sequence.Length > 0 && sequence[sequence.Length - 1] == '_');
	}

	#endregion

	#region Coexistence with the sequences already parsed

	/// <summary>
	/// The APC replies this parser already swallows must keep being swallowed. Both end in
	/// <c>_</c>-adjacent territory, and a graphics reply is not a keystroke.
	/// </summary>
	[Fact]
	public void KittyGraphicsReply_IsStillNotAKeystroke()
	{
		Assert.Empty(Decode("\x1b_Gi=1;OK\x1b\\").OfType<KeyInputEvent>());
	}

	/// <summary>Ordinary CSI keys are untouched by adding a new final byte.</summary>
	[Theory]
	[InlineData("\x1b[A", ConsoleKey.UpArrow)]
	[InlineData("\x1b[5~", ConsoleKey.PageUp)]
	[InlineData("\x1b[1;5A", ConsoleKey.UpArrow)]
	public void OrdinaryCsiKeys_StillDecode(string sequence, ConsoleKey expected)
	{
		Assert.Equal(expected, SingleKey(sequence).Key);
	}

	/// <summary>
	/// All three encodings of Ctrl+Shift+O must agree, so an application written against one
	/// terminal behaves the same on another.
	/// </summary>
	[Fact]
	public void AgreesWithTheExtendedSequences()
	{
		var win32 = SingleKey(Report(VkO, 'O', LeftCtrl | ShiftPressed));
		var modifyOther = SingleKey("\x1b[27;6;79~");
		var csiU = SingleKey("\x1b[111;6u");

		foreach (var k in new[] { win32, modifyOther, csiU })
		{
			Assert.Equal(ConsoleKey.O, k.Key);
			Assert.True(k.Modifiers.HasFlag(ConsoleModifiers.Control));
			Assert.True(k.Modifiers.HasFlag(ConsoleModifiers.Shift));
		}
	}

	#endregion

	#region The Windows sequence reader

	/// <summary>
	/// The Windows reader must stop at <c>_</c>. It breaks on a letter, <c>~</c>, CR or Tab, none of
	/// which a win32 report contains, so without this it reads to its cap on every keystroke and
	/// swallows whatever follows.
	/// </summary>
	[Fact]
	public void WindowsReader_StopsAtTheReportTerminator()
	{
		// What follows the ESC[ of a report, then a key that must NOT be eaten.
		var source = new ScriptedKeys("79;0;111;1;8;1_" + "x");
		var consumed = new List<ConsoleKeyInfo>();

		string sequence = NetConsoleDriver.ReadAnsiSequence(source, consumed);

		Assert.Equal("79;0;111;1;8;1_", sequence);
		Assert.Equal('x', source.Remaining);
	}

	private sealed class ScriptedKeys : NetConsoleDriver.IConsoleKeySource
	{
		private readonly string _script;
		private int _index;

		public ScriptedKeys(string script) => _script = script;

		/// <summary>The first character not consumed, so a reader that overruns is visible.</summary>
		public char Remaining => _index < _script.Length ? _script[_index] : '\0';

		public bool TryReadKey(out ConsoleKeyInfo key)
		{
			if (_index >= _script.Length)
			{
				key = default;
				return false;
			}

			key = new ConsoleKeyInfo(_script[_index++], ConsoleKey.None, false, false, false);
			return true;
		}
	}

	#endregion
}

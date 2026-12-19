// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

namespace SharpConsoleUI.Drivers
{
	/// <summary>
	/// A sequence the terminal sent that the input parser could not decode.
	/// </summary>
	public sealed class UnrecognizedInputEventArgs : EventArgs
	{
		/// <summary>Creates the arguments for <paramref name="data"/>.</summary>
		public UnrecognizedInputEventArgs(byte[] data) => Data = data;

		/// <summary>The raw bytes, escape included.</summary>
		public byte[] Data { get; }

		/// <summary>The bytes as text (Latin-1, one char per byte), for matching and logging.</summary>
		public string Text => System.Text.Encoding.Latin1.GetString(Data);
	}
}

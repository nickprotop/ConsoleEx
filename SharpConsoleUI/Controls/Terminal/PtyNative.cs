// -----------------------------------------------------------------------
// ConsoleEx - A simple console window system for .NET Core
//
// Author: Nikolaos Protopapas
// Email: nikolaos.protopapas@gmail.com
// License: MIT
// -----------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SharpConsoleUI.Controls.Terminal;

/// <summary>
/// Linux P/Invoke bindings for PTY management and process exec.
/// </summary>
[SupportedOSPlatform("linux")]
internal static class PtyNative
{
	[StructLayout(LayoutKind.Sequential)]
	public struct Winsize
	{
		public ushort ws_row, ws_col, ws_xpixel, ws_ypixel;
	}

	// openpty: allocates master+slave fd pair
	[DllImport("libc", SetLastError = true)]
	private static extern int openpty(out int master, out int slave,
		IntPtr name, IntPtr termios, ref Winsize ws);

	// ioctl overloads
	[DllImport("libc", SetLastError = true)]
	private static extern int ioctl(int fd, ulong request, ref Winsize ws);
	[DllImport("libc", SetLastError = true)]
	public static extern int ioctl(int fd, ulong request, int arg);

	// fcntl for FD_CLOEXEC control
	[DllImport("libc", SetLastError = true)]
	private static extern int fcntl(int fd, int cmd, int arg);

	// PTY session setup (used in shim)
	[DllImport("libc", SetLastError = true)]
	public static extern int setsid();
	[DllImport("libc", SetLastError = true)]
	public static extern int dup2(int oldfd, int newfd);
	[DllImport("libc", SetLastError = true)]
	public static extern int close(int fd);

	// exec (replaces current process image)
	[DllImport("libc", SetLastError = true)]
	public static extern int execvp(string file, string?[] argv);

	// Raw fd I/O (used for PTY master reads/writes)
	[DllImport("libc", SetLastError = true)]
	public static extern int read(int fd, byte[] buf, int count);
	[DllImport("libc", SetLastError = true)]
	public static extern int write(int fd, byte[] buf, int count);

	[StructLayout(LayoutKind.Sequential)]
	public struct PollFd
	{
		public int fd;
		public short events, revents;
	}

	[DllImport("libc", SetLastError = true)]
	private static extern int poll([In, Out] PollFd[] fds, ulong count, int timeoutMs);
	[DllImport("libc", SetLastError = true)]
	private static extern int eventfd(uint initial, int flags);

	private const short POLLIN = 1;
	private const int EINTR = 4;
	private const int EFD_CLOEXEC = 0x80000; // Linux

	/// <summary>Makes a descriptor that one thread signals to wake another out of <see cref="WaitReadable"/>.</summary>
	/// <returns>The descriptor, or -1 when there is none to be had.</returns>
	public static int CreateWakeFd() => eventfd(0, EFD_CLOEXEC);

	/// <summary>Signals a descriptor made by <see cref="CreateWakeFd"/>. It stays signalled.</summary>
	public static void Wake(int wakeFd) => write(wakeFd, BitConverter.GetBytes(1UL), sizeof(ulong));

	/// <summary>
	/// Waits until <paramref name="fd"/> has something to read, or has been hung up.
	/// </summary>
	/// <param name="fd">The descriptor to read.</param>
	/// <param name="wakeFd">A second descriptor that also ends the wait, or -1 for none.</param>
	/// <param name="timeoutMs">How long to wait, or -1 for as long as it takes.</param>
	/// <returns>True when a read of <paramref name="fd"/> will not block.</returns>
	public static bool WaitReadable(int fd, int wakeFd, int timeoutMs)
	{
		var fds = new[] { new PollFd { fd = fd, events = POLLIN }, new PollFd { fd = wakeFd, events = POLLIN } };
		int ready;
		do ready = poll(fds, (ulong)fds.Length, timeoutMs);
		while (ready < 0 && Marshal.GetLastPInvokeError() == EINTR);

		// A failed wait answers yes, so the read that follows reports the error itself.
		return ready < 0 || fds[0].revents != 0;
	}

	// Signal delivery
	[DllImport("libc", SetLastError = true)]
	public static extern int kill(int pid, int sig);

	public const int SIGWINCH = 28;

	/// <summary>Hang-up. Sent to the child's process group first, as a terminal close would.</summary>
	public const int SIGHUP = 1;

	/// <summary>Uncatchable kill, used only after SIGHUP has been given time to work.</summary>
	public const int SIGKILL = 9;

	/// <summary>
	/// Signals the child's whole process group rather than just the leader.
	/// <para>
	/// The group is required, not a nicety: the shim calls <c>setsid()</c>, so a command like
	/// <c>sh -c "sleep 30"</c> runs its real work in a grandchild that a bare <c>kill(pid)</c>
	/// would leave orphaned and still holding the PTY open.
	/// </para>
	/// </summary>
	/// <param name="pid">The session leader's pid, which is also the process-group id.</param>
	/// <param name="sig">The signal to deliver.</param>
	public static void KillGroup(int pid, int sig)
	{
		if (pid <= 0) return;
		// A negative pid addresses the process group. If the group is already gone this fails
		// with ESRCH, which is the expected outcome of a race with normal exit, not an error.
		kill(-pid, sig);
	}

	private const int F_SETFD = 2;
	private const int FD_CLOEXEC = 1;

	public const ulong TIOCSWINSZ = 0x5414;  // Linux x86_64
	public const ulong TIOCSCTTY = 0x540E;  // Linux x86_64

	/// <summary>
	/// Opens a PTY pair. Master is close-on-exec; slave is inheritable by the shim child.
	/// </summary>
	public static (int master, int slave) Open(int rows, int cols)
	{
		var ws = new Winsize { ws_row = (ushort)rows, ws_col = (ushort)cols };
		if (openpty(out int master, out int slave, IntPtr.Zero, IntPtr.Zero, ref ws) != 0)
			throw new InvalidOperationException(
				$"openpty failed: errno={Marshal.GetLastPInvokeError()}");

		fcntl(master, F_SETFD, FD_CLOEXEC); // master: shim child must NOT inherit
		fcntl(slave, F_SETFD, 0);          // slave:  shim child MUST inherit

		return (master, slave);
	}

	/// <summary>
	/// Sends TIOCSWINSZ to the master fd, which resizes the PTY and delivers SIGWINCH
	/// to the foreground process group automatically.
	/// </summary>
	public static void Resize(int master, int rows, int cols)
	{
		var ws = new Winsize { ws_row = (ushort)rows, ws_col = (ushort)cols };
		ioctl(master, TIOCSWINSZ, ref ws);
	}
}

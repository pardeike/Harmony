using System;
using System.Linq;
using System.Reflection;

#nullable enable annotations

namespace HarmonyLib
{
	/// <summary>The minimum detail for a log subscription</summary>
	public enum HarmonyLogLevel
	{
		/// <summary>Debug messages and buffered lines</summary>
		Debug,
		/// <summary>Messages written with FileLog.Log</summary>
		Info,
		/// <summary>Patch failures</summary>
		Error
	}

	/// <summary>A message from Harmony and the patch information available when it was written</summary>
	public sealed class HarmonyDiagnostic
	{
		/// <summary>The severity of the message</summary>
		public HarmonyLogLevel Level { get; }
		/// <summary>The message without file indentation</summary>
		public string Message { get; }
		/// <summary>The original method or constructor, if known</summary>
		public MethodBase? Original { get; }
		/// <summary>The Harmony ID, if known</summary>
		public string? Owner { get; }
		/// <summary>The exception that caused a patch to fail, if any</summary>
		public Exception? Exception { get; }

		HarmonyDiagnostic(HarmonyLogLevel level, string message, MethodBase? original, string? owner, Exception? exception)
		{
			Level = level;
			Message = message;
			Original = original;
			Owner = owner;
			Exception = exception;
		}

		internal sealed class Subscription(Action<HarmonyDiagnostic> listener, HarmonyLogLevel minimum) : IDisposable
		{
			internal readonly Action<HarmonyDiagnostic> Listener = listener;
			internal readonly HarmonyLogLevel Minimum = minimum;

			internal void Add()
			{
				lock (sync) subscriptions = [.. subscriptions, this];
			}

			public void Dispose()
			{
				lock (sync)
					if (Array.IndexOf(subscriptions, this) >= 0)
						subscriptions = subscriptions.Where(item => item != this).ToArray();
			}
		}

		static readonly object sync = new();
		static volatile Subscription[] subscriptions = [];
		[ThreadStatic] static bool delivering;

		internal static bool HasListeners => subscriptions.Length != 0 && !delivering;

		internal static void Send(HarmonyLogLevel level, string? message, MethodBase? original = null, string? owner = null, Exception? exception = null)
		{
			var snapshot = subscriptions;
			if (snapshot.Length == 0 || delivering) return;
			HarmonyDiagnostic? entry = null;
			delivering = true;
			try
			{
				foreach (var subscription in snapshot)
				{
					if (level < subscription.Minimum) continue;
					entry ??= new HarmonyDiagnostic(level, message ?? "", original, owner, exception);
					try { subscription.Listener(entry); }
					catch (Exception) { /* A logger must not change the result of patching. */ }
				}
			}
			finally { delivering = false; }
		}
	}
}

using HarmonyLib;
using HarmonyLibTests.Assets;
using HarmonyLibTests.Assets.Methods;
using HarmonyLibTests.Assets.Structs;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;

#if NET6_0_OR_GREATER
using System.Net.Http;
using System.Reflection.Emit;
#else
using System.Reflection.Emit;
#endif

namespace HarmonyLibTests.Patching
{
	[TestFixture, NonParallelizable]
	public class Specials : TestLogger
	{
		[Test]
		public void Test_HttpWebRequestGetResponse()
		{
#if NET6_0_OR_GREATER
			var original = SymbolExtensions.GetMethodInfo(() => new HttpClient().Send(default));
#else
			var t_WebRequest = typeof(HttpWebRequest);
			Assert.NotNull(t_WebRequest);
			var original = AccessTools.DeclaredMethod(t_WebRequest, nameof(HttpWebRequest.GetResponse));
#endif
			Assert.NotNull(original);

			var prefix = SymbolExtensions.GetMethodInfo(() => HttpWebRequestPatches.Prefix());
			var postfix = SymbolExtensions.GetMethodInfo(() => HttpWebRequestPatches.Postfix());

			var instance = new Harmony("test");
			Assert.NotNull(instance);
			_ = instance.Patch(original, new HarmonyMethod(prefix), new HarmonyMethod(postfix));

			HttpWebRequestPatches.ResetTest();

			// Exercise the real HTTP implementation without depending on DNS, proxies or an external server.
			var listener = new TcpListener(IPAddress.Loopback, 0);
			listener.Start();
			var url = $"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/";
			Exception serverError = null;
			var server = new Thread(() =>
			{
				try
				{
					using var connection = listener.AcceptTcpClient();
					connection.ReceiveTimeout = 10000;
					connection.SendTimeout = 10000;
					using var stream = connection.GetStream();
					using var reader = new StreamReader(stream);
					while (!string.IsNullOrEmpty(reader.ReadLine())) { }
					var reply = Encoding.ASCII.GetBytes("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n");
					stream.Write(reply, 0, reply.Length);
				}
				catch (Exception ex) { serverError = ex; }
			})
			{ IsBackground = true };
			server.Start();
			try
			{
#if NET6_0_OR_GREATER
				using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(10) };
				using var webRequest = new HttpRequestMessage(HttpMethod.Get, url);
				using var response = client.Send(webRequest);
				Assert.AreEqual(HttpStatusCode.NoContent, response.StatusCode);
#else
				var request = WebRequest.Create(url);
				Assert.AreEqual(request.GetType(), t_WebRequest);
				request.Proxy = null;
				request.Timeout = 10000;
				using var response = request.GetResponse();
				Assert.AreEqual(HttpStatusCode.NoContent, ((HttpWebResponse)response).StatusCode);
#endif

				Assert.True(HttpWebRequestPatches.prefixCalled, "Prefix not called");
				Assert.True(HttpWebRequestPatches.postfixCalled, "Postfix not called");
			}
			finally
			{
				listener.Stop();
				var stopped = server.Join(10000);
				instance.Unpatch(original, HarmonyPatchType.All, instance.Id);
				Assert.True(stopped, "Loopback HTTP server did not stop");
			}
			Assert.IsNull(serverError, "Loopback HTTP server failed");
		}

		[Test]
		public void Test_PatchResultRef()
		{
			ResultRefStruct.numbersPrefix = [0, 0];
			ResultRefStruct.numbersPostfix = [0, 0];
			ResultRefStruct.numbersPostfixWithNull = [0];
			ResultRefStruct.numbersFinalizer = [0];
			ResultRefStruct.numbersMixed = [0, 0];

			var test = new ResultRefStruct();

			var instance = new Harmony("result-ref-test");
			Assert.NotNull(instance);
			var processor = instance.CreateClassProcessor(typeof(ResultRefStruct_Patch));
			Assert.NotNull(processor, "processor");

			test.ToPrefix() = 1;
			test.ToPostfix() = 2;
			test.ToPostfixWithNull() = 3;
			test.ToMixed() = 5;

			Assert.AreEqual(new[] { 1, 0 }, ResultRefStruct.numbersPrefix);
			Assert.AreEqual(new[] { 2, 0 }, ResultRefStruct.numbersPostfix);
			Assert.AreEqual(new[] { 3 }, ResultRefStruct.numbersPostfixWithNull);
			_ = Assert.Throws<Exception>(() => test.ToFinalizer(), "ToFinalizer method does not throw");
			Assert.AreEqual(new[] { 5, 0 }, ResultRefStruct.numbersMixed);

			var replacements = processor.Patch();
			Assert.NotNull(replacements, "replacements");

			test.ToPrefix() = -1;
			test.ToPostfix() = -2;
			test.ToPostfixWithNull() = -3;
			test.ToFinalizer() = -4;
			test.ToMixed() = -5;

			Assert.AreEqual(new[] { 1, -1 }, ResultRefStruct.numbersPrefix);
			Assert.AreEqual(new[] { 2, -2 }, ResultRefStruct.numbersPostfix);
			Assert.AreEqual(new[] { -3 }, ResultRefStruct.numbersPostfixWithNull);
			Assert.AreEqual(new[] { -4 }, ResultRefStruct.numbersFinalizer);
			Assert.AreEqual(new[] { 42, -5 }, ResultRefStruct.numbersMixed);
		}

		[Test]
		public void Test_Patch_ConcreteClass()
		{
			var instance = new Harmony("special-case-1");
			Assert.NotNull(instance, "instance");
			var processor = instance.CreateClassProcessor(typeof(ConcreteClass_Patch));
			Assert.NotNull(processor, "processor");

			var someStruct1 = new ConcreteClass().Method("test", new AnotherStruct());
			Assert.True(someStruct1.accepted, "someStruct1.accepted");

			var replacements = processor.Patch();
			Assert.NotNull(replacements, "replacements");
			Assert.AreEqual(1, replacements.Count);

			var someStruct2 = new ConcreteClass().Method("test", new AnotherStruct());
			Assert.True(someStruct2.accepted, "someStruct2.accepted");
		}

		[Test, NonParallelizable]
		public void Test_Patch_Returning_Structs([Values(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20)] int n, [Values("I", "S")] string type)
		{
			var name = $"{type}M{n:D2}";

			var patchClass = typeof(ReturningStructs_Patch);
			Assert.NotNull(patchClass);

			var prefix = SymbolExtensions.GetMethodInfo(() => ReturningStructs_Patch.Prefix(null));
			Assert.NotNull(prefix);

			var instance = new Harmony("returning-structs");
			Assert.NotNull(instance);

			var cls = AccessTools.TypeByName($"HarmonyLibTests.Assets.Methods.ReturningStructs_{type}{n:D2}");
			Assert.NotNull(cls, "type");
			var method = AccessTools.DeclaredMethod(cls, name);
			Assert.NotNull(method, "method");

			var replacement = instance.Patch(method, new HarmonyMethod(prefix));
			Assert.NotNull(replacement, "replacement");

			var clsInstance = Activator.CreateInstance(cls);
			var original = AccessTools.DeclaredMethod(cls, name);
			Assert.NotNull(original, $"{name}: original");
			var result = original.Invoke(type == "S" ? null : clsInstance, ["test"]);
			Assert.NotNull(result, $"{name}: result");
			Assert.AreEqual($"St{n:D2}", result.GetType().Name);
		}

		// MonoMod#368: x86 Mono passes even a four-byte struct through a hidden return buffer.
		sealed class SmallStructSource
		{
			[MethodImpl(MethodImplOptions.NoInlining)]
			public St04 Read(int value) => new() { b1 = (byte)value, b4 = (byte)(value >> 8) };
		}

		static void IncrementLastByte(ref St04 __result) => __result.b4++;

		[Test]
		public void Repeated_instance_calls_return_the_patched_small_struct()
		{
			var source = new SmallStructSource();
			var harmony = new Harmony("test.small.struct.return");
			var target = SymbolExtensions.GetMethodInfo(() => source.Read(0));
			try
			{
				harmony.Patch(target, postfix: new HarmonyMethod(typeof(Specials), nameof(IncrementLastByte)));
				for (var i = 0; i < 1024; i++)
				{
					var result = source.Read(i);
					if (result.b1 != (byte)i || result.b4 != (i >> 8) + 1)
						Assert.Fail($"Call {i} returned bytes {result.b1} and {result.b4}.");
				}
			}
			finally { harmony.UnpatchAll(harmony.Id); }
			Assert.AreEqual(3, source.Read(768).b4);
		}

		[Test]
		public void Test_PatchException()
		{
			var test = new DeadEndCode();

			var instance = new Harmony("test");
			Assert.NotNull(instance);
			var original = AccessTools.Method(typeof(DeadEndCode), nameof(DeadEndCode.Method));
			Assert.NotNull(original);
			var prefix = AccessTools.Method(typeof(DeadEndCode_Patch1), nameof(DeadEndCode_Patch1.Prefix));
			Assert.NotNull(prefix);
			var postfix = AccessTools.Method(typeof(DeadEndCode_Patch1), nameof(DeadEndCode_Patch1.Postfix));
			Assert.NotNull(postfix);
			var prefixWithControl =
				AccessTools.Method(typeof(DeadEndCode_Patch1), nameof(DeadEndCode_Patch1.PrefixWithControl));
			Assert.NotNull(postfix);

			// run original
			try
			{
				_ = test.Method();
				Assert.Fail("expecting format exception");
			}
			catch (FormatException ex)
			{
				Assert.NotNull(ex);
			}

			// patch: +prefix
			var newMethod = instance.Patch(original, prefix: new HarmonyMethod(prefix));
			Assert.NotNull(newMethod);

			// run original with prefix
			DeadEndCode_Patch1.prefixCalled = false;
			try
			{
				_ = test.Method();
				Assert.Fail("expecting format exception");
			}
			catch (Exception ex)
			{
				Assert.NotNull(ex as FormatException);
			}
			Assert.True(DeadEndCode_Patch1.prefixCalled);


			var isMonoRuntime = AccessTools.IsMonoRuntime;
			var harmonyMethodPostfix = new HarmonyMethod(postfix);
			// patch: +postfix
			if (isMonoRuntime)
			{
				// mono should fail
				try
				{
					_ = instance.Patch(original, postfix: harmonyMethodPostfix);
					Assert.Fail("expecting patch exception");
				}
				catch (Exception ex)
				{
					Assert.NotNull(ex as InvalidProgramException);
				}
			}
			else
			{
				// non-mono can add postfix to methods ending in dead code

				_ = instance.Patch(original, postfix: harmonyMethodPostfix);
				DeadEndCode_Patch1.prefixCalled = false;
				DeadEndCode_Patch1.postfixCalled = false;
				// run original
				try
				{
					_ = test.Method();
					Assert.Fail("expecting format exception");
				}
				catch (FormatException ex)
				{
					Assert.NotNull(ex);
					Assert.True(DeadEndCode_Patch1.prefixCalled);
					Assert.False(DeadEndCode_Patch1.postfixCalled);
				}
			}

			_ = instance.Patch(original,
				prefix: new HarmonyMethod(prefixWithControl),
				postfix: isMonoRuntime ? harmonyMethodPostfix : null
			);
			DeadEndCode_Patch1.prefixCalled = false;
			DeadEndCode_Patch1.postfixCalled = false;
			_ = test.Method();
			Assert.True(DeadEndCode_Patch1.prefixCalled);
			Assert.True(DeadEndCode_Patch1.postfixCalled);
		}

		[Test]
		public void Test_PatchingLateThrow1()
		{
			var patchClass = typeof(LateThrowClass_Patch1);
			Assert.NotNull(patchClass);

			new LateThrowClass1().Method("AB");
			try
			{
				new LateThrowClass1().Method("");
				Assert.Fail("expecting exception");
			}
			catch (ArgumentException ex)
			{
				Assert.AreEqual(ex.Message, "fail");
			}

			var instance = new Harmony("test");
			Assert.NotNull(instance);
			var patcher = instance.CreateClassProcessor(patchClass);
			Assert.NotNull(patcher);
			Assert.NotNull(patcher.Patch());

			LateThrowClass_Patch1.prefixCalled = false;
			LateThrowClass_Patch1.postfixCalled = false;
			new LateThrowClass1().Method("AB");
			Assert.True(LateThrowClass_Patch1.prefixCalled);
			Assert.True(LateThrowClass_Patch1.postfixCalled);

			LateThrowClass_Patch1.prefixCalled = false;
			LateThrowClass_Patch1.postfixCalled = false;
			try
			{
				new LateThrowClass1().Method("");
				Assert.Fail("expecting exception");
			}
			catch (ArgumentException ex)
			{
				Assert.AreEqual(ex.Message, "fail");
			}
			Assert.True(LateThrowClass_Patch1.prefixCalled);
			Assert.False(LateThrowClass_Patch1.postfixCalled);

			LateThrowClass_Patch1.prefixCalled = false;
			LateThrowClass_Patch1.postfixCalled = false;
			new LateThrowClass1().Method("AB");
			Assert.True(LateThrowClass_Patch1.prefixCalled);
			Assert.True(LateThrowClass_Patch1.postfixCalled);
		}

		[Test]
		public void Test_PatchingLateThrow2()
		{
			var patchClass = typeof(LateThrowClass_Patch2);
			Assert.NotNull(patchClass);

			new LateThrowClass2().Method(0);

			var instance = new Harmony("test");
			Assert.NotNull(instance);
			var patcher = instance.CreateClassProcessor(patchClass);
			Assert.NotNull(patcher);
			Assert.NotNull(patcher.Patch());

			LateThrowClass_Patch2.prefixCalled = false;
			LateThrowClass_Patch2.postfixCalled = false;
			new LateThrowClass2().Method(0);
			Assert.True(LateThrowClass_Patch2.prefixCalled);
			Assert.True(LateThrowClass_Patch2.postfixCalled);
		}

		[Test]
		public void Test_PatchExceptionWithCleanup2()
		{
			if (AccessTools.IsMonoRuntime is false)
				return; // Assert.Ignore("Only mono allows for detailed IL exceptions. Test ignored.");

			var patchClass = typeof(DeadEndCode_Patch3);
			Assert.NotNull(patchClass);

			var instance = new Harmony("test");
			Assert.NotNull(instance, "Harmony instance");
			var patcher = instance.CreateClassProcessor(patchClass);
			Assert.NotNull(patcher, "Patch processor");
			try
			{
				_ = patcher.Patch();
				Assert.Fail("expecting exception");
			}
			catch (HarmonyException ex)
			{
				Assert.NotNull(ex.InnerException);
				Assert.IsInstanceOf<ArgumentException>(ex.InnerException);
				Assert.AreEqual("Test", ex.InnerException.Message);
				return;
			}
			Assert.Fail("Patch should throw HarmonyException");
		}

		[Test]
		public void Test_PatchExceptionWithCleanup3()
		{
			if (AccessTools.IsMonoRuntime is false)
				return; // Assert.Ignore("Only mono allows for detailed IL exceptions. Test ignored.");

			var patchClass = typeof(DeadEndCode_Patch4);
			Assert.NotNull(patchClass);

			var instance = new Harmony("test");
			Assert.NotNull(instance, "Harmony instance");
			var patcher = instance.CreateClassProcessor(patchClass);
			Assert.NotNull(patcher, "Patch processor");
			_ = patcher.Patch();
		}

		[Test]
		public void Test_PatchExternalMethod()
		{
			var patchClass = typeof(ExternalMethod_Patch);
			Assert.NotNull(patchClass);

			var instance = new Harmony("test");
			Assert.NotNull(instance, "Harmony instance");
			var patcher = instance.CreateClassProcessor(patchClass);
			Assert.NotNull(patcher, "Patch processor");
			_ = patcher.Patch();
		}

		[Test]
		public void Test_PatchEventHandler()
		{
			var patchClass = typeof(EventHandlerTestClass_Patch);
			Assert.NotNull(patchClass);

			var instance = new Harmony("test");
			Assert.NotNull(instance, "Harmony instance");
			var patcher = instance.CreateClassProcessor(patchClass);
			Assert.NotNull(patcher, "Patch processor");
			var patched = patcher.Patch();
			Assert.AreEqual(1, patched.Count);
			Assert.NotNull(patched[0]);

			new EventHandlerTestClass().Run();
		}

		[Test]
		public void Test_PatchMarshalledClass()
		{
			var patchClass = typeof(MarshalledTestClass_Patch);
			Assert.NotNull(patchClass);

			var instance = new Harmony("test");
			Assert.NotNull(instance, "Harmony instance");
			var patcher = instance.CreateClassProcessor(patchClass);
			Assert.NotNull(patcher, "Patch processor");
			var patched = patcher.Patch();
			Assert.AreEqual(1, patched.Count);
			Assert.NotNull(patched[0]);

			new MarshalledTestClass().Run();
		}

		[Test]
		public void Test_MarshalledWithEventHandler1()
		{
			var patchClass = typeof(MarshalledWithEventHandlerTest1Class_Patch);
			Assert.NotNull(patchClass);

			var instance = new Harmony("test");
			Assert.NotNull(instance, "Harmony instance");
			var patcher = instance.CreateClassProcessor(patchClass);
			Assert.NotNull(patcher, "Patch processor");
			var patched = patcher.Patch();
			Assert.AreEqual(1, patched.Count);
			Assert.NotNull(patched[0]);

			new MarshalledWithEventHandlerTest1Class().Run();
		}

		[Test]
		public void Test_MarshalledWithEventHandler2()
		{
			var patchClass = typeof(MarshalledWithEventHandlerTest2Class_Patch);
			Assert.NotNull(patchClass);

			var instance = new Harmony("test");
			Assert.NotNull(instance, "Harmony instance");
			var patcher = instance.CreateClassProcessor(patchClass);
			Assert.NotNull(patcher, "Patch processor");
			var patched = patcher.Patch();
			Assert.AreEqual(1, patched.Count);
			Assert.NotNull(patched[0]);

			new MarshalledWithEventHandlerTest2Class().Run();
		}

		[Test]
		public void Test_CallClosure()
		{
			CodeInstruction.State.closureCache.Clear();
			var instance = new ClassTestingCallClosure
			{
				field1 = "test",
				field2 = "tobereplaced"
			};

			var code1 = instance.WIthoutContext();
			var action1 = code1.operand as DynamicMethod;
			Assert.NotNull(action1);
			var result = action1.Invoke(null, ["TEST"]);
			Assert.AreEqual(result, "[TEST]");
			Assert.AreEqual(CodeInstruction.State.closureCache.Count, 0);

			var code2 = instance.WithContext();
			Assert.AreEqual(instance.field1, "test");
			Assert.AreEqual(instance.field2, "tobereplaced");
			var action2 = code2.operand as DynamicMethod;
			Assert.NotNull(action2);
			_ = action2.Invoke(null, []);
			Assert.AreEqual(instance.field1, "test");
			Assert.AreEqual(instance.field2, "test");
			Assert.AreEqual(CodeInstruction.State.closureCache.Count, 1);

			_ = instance.WithContext();
			Assert.AreEqual(CodeInstruction.State.closureCache.Count, 2);
		}

		[Test]
		public void Test_PatchEnumerables()
		{
			var type = AccessTools.InnerTypes(typeof(ClassTestingIEnumerable)).FirstOrDefault();
			Assert.NotNull(type);
			var harmony = new Harmony("test");
			var method = AccessTools.DeclaredMethod(type, "MoveNext");
			Assert.NotNull(method);
			_ = harmony.Patch(method);
		}
	}
}

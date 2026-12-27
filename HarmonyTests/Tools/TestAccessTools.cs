using HarmonyLib;
using HarmonyLibTests.Assets;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using static HarmonyLibTests.Assets.AccessToolsMethodDelegate;
#if NETCOREAPP
using System.Linq;
#endif

namespace HarmonyLibTests.Tools
{
	[TestFixture, NonParallelizable]
	public class Test_AccessTools : TestLogger
	{
		private static readonly string TempAssemblyDirectory = TestTools.GetAssemblyTempDirectory();

		[OneTimeSetUp]
		public void CreateAndUnloadTestDummyAssemblies() => TestTools.RunInIsolationContext(CreateTestDummyAssemblies);

		// Comment out following attribute if you want to keep the dummy assembly files after the test runs.
		[OneTimeTearDown]
		public void DeleteTestDummyAssemblies()
		{
			foreach (var dummyAssemblyFileName in Directory.GetFiles(TempAssemblyDirectory, "HarmonyTestsDummyAssembly*"))
			{
				try
				{
					File.Delete(dummyAssemblyFileName);
				}
				catch (Exception ex)
				{
					TestTools.WriteLine($"Could not delete {dummyAssemblyFileName} during {nameof(DeleteTestDummyAssemblies)} due to {ex}", true);
				}
			}

			// Clean up the temp directory
			try
			{
				Directory.Delete(TempAssemblyDirectory, true);
			}
			catch (Exception ex)
			{
				TestTools.WriteLine($"Could not delete temp directory {TempAssemblyDirectory} during {nameof(DeleteTestDummyAssemblies)} due to {ex}", true);
			}
		}

		static void CreateTestDummyAssemblies(ITestIsolationContext context)
		{
			var dummyAssemblyA = DefineAssembly("HarmonyTestsDummyAssemblyA",
				moduleBuilder => moduleBuilder.DefineType("HarmonyTestsDummyAssemblyA.Class1", TypeAttributes.Public));
			// Explicitly NOT saving HarmonyTestsDummyAssemblyA.
			var dummyAssemblyB = DefineAssembly("HarmonyTestsDummyAssemblyB",
				moduleBuilder => moduleBuilder.DefineType("HarmonyTestsDummyAssemblyB.Class1", TypeAttributes.Public,
					parent: dummyAssemblyA.GetType("HarmonyTestsDummyAssemblyA.Class1")),
				moduleBuilder => moduleBuilder.DefineType("HarmonyTestsDummyAssemblyB.Class2", TypeAttributes.Public));
			// HarmonyTestsDummyAssemblyB, if loaded, becomes an invalid assembly due to missing HarmonyTestsDummyAssemblyA.
			SaveAssembly(dummyAssemblyB);
			// HarmonyTestsDummyAssemblyC is just another (valid) assembly to be loaded after HarmonyTestsDummyAssemblyB.
			var dummyAssemblyC = DefineAssembly("HarmonyTestsDummyAssemblyC",
				moduleBuilder => moduleBuilder.DefineType("HarmonyTestsDummyAssemblyC.Class1", TypeAttributes.Public));
			SaveAssembly(dummyAssemblyC);
		}

		static AssemblyBuilder DefineAssembly(string assemblyName, params Func<ModuleBuilder, TypeBuilder>[] defineTypeFuncs)
		{
#if NETCOREAPP
			var assemblyBuilder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(assemblyName), AssemblyBuilderAccess.RunAndCollect);
			var moduleBuilder = assemblyBuilder.DefineDynamicModule("module");
#else
			var assemblyBuilder = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName(assemblyName), AssemblyBuilderAccess.Save,
				TempAssemblyDirectory);
			var moduleBuilder = assemblyBuilder.DefineDynamicModule("module", assemblyName + ".dll");
#endif
			foreach (var defineTypeFunc in defineTypeFuncs)
				_ = defineTypeFunc(moduleBuilder)?.CreateType();
			return assemblyBuilder;
		}

		static void SaveAssembly(AssemblyBuilder assemblyBuilder)
		{
			var assemblyFileName = assemblyBuilder.GetName().Name + ".dll";
#if NETCOREAPP
			// For some reason, ILPack requires referenced dynamic assemblies to be passed in rather than looking them up itself.
			var currentAssemblies = AppDomain.CurrentDomain.GetAssemblies();
			var referencedDynamicAssemblies = assemblyBuilder.GetReferencedAssemblies()
				.Select(referencedAssemblyName => currentAssemblies.FirstOrDefault(assembly => assembly.FullName == referencedAssemblyName.FullName))
				.Where(referencedAssembly => referencedAssembly is not null && referencedAssembly.IsDynamic)
				.ToArray();
			// ILPack currently has an issue where the dynamic assembly has an assembly reference to the runtime assembly (System.Private.CoreLib)
			// rather than reference assembly (System.Runtime). This causes issues for decompilers, but is fine for loading via Assembly.Load et all,
			// since the .NET Core runtime assemblies are definitely already accessible and loaded.
			new Lokad.ILPack.AssemblyGenerator().GenerateAssembly(assemblyBuilder, referencedDynamicAssemblies,
				Path.Combine(TempAssemblyDirectory, assemblyFileName));
#else
			assemblyBuilder.Save(assemblyFileName);
#endif
		}

		[Test, NonParallelizable]
		public void Test_AccessTools_TypeByName_CurrentAssemblies()
		{
			Assert.NotNull(AccessTools.TypeByName(typeof(Harmony).FullName));
			Assert.NotNull(AccessTools.TypeByName(typeof(Test_AccessTools).FullName));
			Assert.Null(AccessTools.TypeByName("HarmonyTestsDummyAssemblyA.Class1"));
			Assert.Null(AccessTools.TypeByName("HarmonyTestsDummyAssemblyB.Class1"));
			Assert.Null(AccessTools.TypeByName("HarmonyTestsDummyAssemblyB.Class2"));
			Assert.Null(AccessTools.TypeByName("HarmonyTestsDummyAssemblyC.Class1"));
			Assert.Null(AccessTools.TypeByName("IAmALittleTeaPot.ShortAndStout"));
		}

		[Test, NonParallelizable]
		public void Test_AccessTools_TypeSearch_CurrentAssemblies()
		{
			Assert.NotNull(AccessTools.TypeSearch(new Regex("^HarmonyLib\\.Harmony$")), "Harmony");
			Assert.NotNull(AccessTools.TypeSearch(new Regex(".+\\.Test_.+Tools$")), "Test_AccessTools");
			Assert.NotNull(AccessTools.TypeSearch(new Regex("harmony.+?tests\\..+ttools", RegexOptions.IgnoreCase)), "HarmonyLibTests.TestTools");
		}

		[Test, NonParallelizable]
		public void Test_AccessTools_TypeByName_InvalidAssembly()
		{
			TestTools.RunInIsolationContext(TestTypeByNameWithInvalidAssembly);
			// Sanity check that TypeByName works as if the test dummy assemblies never existed.
			Test_AccessTools_TypeByName_CurrentAssemblies();
		}

		[Test, NonParallelizable]
		public void Test_AccessTools_TypeByName_NoInvalidAssembly()
		{
			TestTools.RunInIsolationContext(TestTypeByNameWithNoInvalidAssembly);
			// Sanity check that TypeByName works as if the test dummy assemblies never existed.
			Test_AccessTools_TypeByName_CurrentAssemblies();
		}

		[Test]
		public void Test_AccessTools_TypeSearch_CacheInvalidation()
		{
			AccessTools.ClearTypeSearchCache();

			var search = new Regex("HarmonyTestsDummyAssemblyD\\.Class1$");
			Assert.Null(AccessTools.TypeSearch(search));

			var dummy = DefineAssembly("HarmonyTestsDummyAssemblyD", module => module.DefineType("HarmonyTestsDummyAssemblyD.Class1", TypeAttributes.Public));
			SaveAssembly(dummy);

			// ask the parent domain to load it so that it persists after the context is unloaded.
			TestTools.RunInIsolationContext(ctx => ctx.ParentCallback(name =>
			{
				var asmBytes = File.ReadAllBytes(Path.Combine(TempAssemblyDirectory, name + ".dll"));
				_ = Assembly.Load(asmBytes);
			}, "HarmonyTestsDummyAssemblyD"));

			Assert.Null(AccessTools.TypeSearch(search));

			AccessTools.ClearTypeSearchCache();
			Assert.NotNull(AccessTools.TypeSearch(search));
		}

		static void TestTypeByNameWithInvalidAssembly(ITestIsolationContext context)
		{
			// HarmonyTestsDummyAssemblyB has a dependency on HarmonyTestsDummyAssemblyA, but we've ensured that
			// HarmonyTestsDummyAssemblyA.dll is NOT available (i.e. not in HarmonyTests output dir).
			context.AssemblyLoad("HarmonyTestsDummyAssemblyB");
			context.AssemblyLoad("HarmonyTestsDummyAssemblyC");

			// Even if 0Harmony.dll isn't loaded yet and thus would be automatically loaded after the invalid assemblies,
			// TypeByName tries Type.GetType first, which always works for a type in the executing assembly (0Harmony.dll).
			Assert.NotNull(AccessTools.TypeByName(typeof(Harmony).FullName), "Harmony");

			// The current executing assembly (HarmonyTests.dll) was definitely already loaded before above loads.
			Assert.NotNull(AccessTools.TypeByName(typeof(Test_AccessTools).FullName), "Test_AccessTools");

			// HarmonyTestsDummyAssemblyA is explicitly missing, so it's the same as the unknown type case - see below.
			Assert.Null(AccessTools.TypeByName("HarmonyTestsDummyAssemblyA.Class1"), "HarmonyTestsDummyAssemblyA.Class1");

			// HarmonyTestsDummyAssemblyB.GetTypes() should throw ReflectionTypeLoadException due to missing HarmonyTestsDummyAssemblyA,
			// but this is caught and returns successfully loaded types.
			// HarmonyTestsDummyAssemblyB.Class1 depends on HarmonyTestsDummyAssemblyA, so it's not loaded successfully.
			if (AccessTools.IsMonoRuntime)
			{
				// Mono loads it just fine and since TypeByName uses Assembly.GetType() it will return the type
				Assert.NotNull(AccessTools.TypeByName("HarmonyTestsDummyAssemblyB.Class1"), "HarmonyTestsDummyAssemblyB.Class1");
			}
			else
			{
				// With .NET Core/Framework calling Assembly.GetType() will return null
				Assert.Null(AccessTools.TypeByName("HarmonyTestsDummyAssemblyB.Class1"), "HarmonyTestsDummyAssemblyB.Class1");
			}

			// HarmonyTestsDummyAssemblyB.Class2 doesn't depend on HarmonyTestsDummyAssemblyA, so it's loaded successfully.
			Assert.NotNull(AccessTools.TypeByName("HarmonyTestsDummyAssemblyB.Class2"), "HarmonyTestsDummyAssemblyB.Class2");

			// TypeByName's search should find HarmonyTestsDummyAssemblyB before HarmonyTestsDummyAssemblyC, but this is fine.
			Assert.NotNull(AccessTools.TypeByName("HarmonyTestsDummyAssemblyC.Class1"), "HarmonyTestsDummyAssemblyC.Class1");

			// TypeByName's search for an unknown type should always find HarmonyTestsDummyAssemblyB first, which is again fine.
			Assert.Null(AccessTools.TypeByName("IAmALittleTeaPot.ShortAndStout"), "IAmALittleTeaPot.ShortAndStout");
		}

		static void TestTypeByNameWithNoInvalidAssembly(ITestIsolationContext context)
		{
			context.AssemblyLoad("HarmonyTestsDummyAssemblyC");
			Assert.NotNull(AccessTools.TypeByName(typeof(Harmony).FullName));
			Assert.NotNull(AccessTools.TypeByName(typeof(Test_AccessTools).FullName));
			Assert.Null(AccessTools.TypeByName("HarmonyTestsDummyAssemblyA.Class1"));
			Assert.Null(AccessTools.TypeByName("HarmonyTestsDummyAssemblyB.Class1"));
			Assert.Null(AccessTools.TypeByName("HarmonyTestsDummyAssemblyB.Class2"));
			Assert.NotNull(AccessTools.TypeByName("HarmonyTestsDummyAssemblyC.Class1"));
			Assert.Null(AccessTools.TypeByName("IAmALittleTeaPot.ShortAndStout"));
		}

		[Test]
		public void Test_AccessTools_Field1()
		{
			var type = typeof(AccessToolsClass);

			Assert.Null(AccessTools.DeclaredField(null, null));
			Assert.Null(AccessTools.DeclaredField(type, null));
			Assert.Null(AccessTools.DeclaredField(null, "field1"));
			Assert.Null(AccessTools.DeclaredField(type, "unknown"));

			var field = AccessTools.DeclaredField(type, "field1");
			Assert.NotNull(field);
			Assert.AreEqual(type, field.DeclaringType);
			Assert.AreEqual("field1", field.Name);
		}

		[Test]
		public void Test_AccessTools_Field2()
		{
			var classType = typeof(AccessToolsClass);
			Assert.NotNull(AccessTools.Field(classType, "field1"));
			Assert.NotNull(AccessTools.DeclaredField(classType, "field1"));
			Assert.Null(AccessTools.Field(classType, "unknown"));
			Assert.Null(AccessTools.DeclaredField(classType, "unknown"));

			var subclassType = typeof(AccessToolsSubClass);
			Assert.NotNull(AccessTools.Field(subclassType, "field1"));
			Assert.Null(AccessTools.DeclaredField(subclassType, "field1"));
			Assert.Null(AccessTools.Field(subclassType, "unknown"));
			Assert.Null(AccessTools.DeclaredField(subclassType, "unknown"));

			var structType = typeof(AccessToolsStruct);
			Assert.NotNull(AccessTools.Field(structType, "structField1"));
			Assert.NotNull(AccessTools.DeclaredField(structType, "structField1"));
			Assert.Null(AccessTools.Field(structType, "unknown"));
			Assert.Null(AccessTools.DeclaredField(structType, "unknown"));

			var interfaceType = typeof(IAccessToolsType);
			Assert.Null(AccessTools.Field(interfaceType, "unknown"));
			Assert.Null(AccessTools.DeclaredField(interfaceType, "unknown"));
		}

		[Test]
		public void Test_AccessTools_Property1()
		{
			var type = typeof(AccessToolsClass);

			Assert.Null(AccessTools.Property(null, null));
			Assert.Null(AccessTools.Property(type, null));
			Assert.Null(AccessTools.Property(null, "Property1"));
			Assert.Null(AccessTools.Property(type, "unknown"));

			var prop = AccessTools.Property(type, "Property1");
			Assert.NotNull(prop);
			Assert.AreEqual(type, prop.DeclaringType);
			Assert.AreEqual("Property1", prop.Name);
		}

		[Test]
		public void Test_AccessTools_Property2()
		{
			var classType = typeof(AccessToolsClass);
			Assert.NotNull(AccessTools.Property(classType, "Property1"));
			Assert.NotNull(AccessTools.DeclaredProperty(classType, "Property1"));
			Assert.Null(AccessTools.Property(classType, "unknown"));
			Assert.Null(AccessTools.DeclaredProperty(classType, "unknown"));

			var subclassType = typeof(AccessToolsSubClass);
			Assert.NotNull(AccessTools.Property(subclassType, "Property1"));
			Assert.Null(AccessTools.DeclaredProperty(subclassType, "Property1"));
			Assert.Null(AccessTools.Property(subclassType, "unknown"));
			Assert.Null(AccessTools.DeclaredProperty(subclassType, "unknown"));

			var structType = typeof(AccessToolsStruct);
			Assert.NotNull(AccessTools.Property(structType, "Property1"));
			Assert.NotNull(AccessTools.DeclaredProperty(structType, "Property1"));
			Assert.Null(AccessTools.Property(structType, "unknown"));
			Assert.Null(AccessTools.DeclaredProperty(structType, "unknown"));

			var interfaceType = typeof(IAccessToolsType);
			Assert.NotNull(AccessTools.Property(interfaceType, "Property1"));
			Assert.NotNull(AccessTools.DeclaredProperty(interfaceType, "Property1"));
			Assert.Null(AccessTools.Property(interfaceType, "unknown"));
			Assert.Null(AccessTools.DeclaredProperty(interfaceType, "unknown"));
		}

		[Test]
		public void Test_AccessTools_PropertyIndexer()
		{
			var classType = typeof(AccessToolsClass);
			Assert.NotNull(AccessTools.Property(classType, "Item"));
			Assert.NotNull(AccessTools.DeclaredProperty(classType, "Item"));

			var subclassType = typeof(AccessToolsSubClass);
			Assert.NotNull(AccessTools.Property(subclassType, "Item"));
			Assert.Null(AccessTools.DeclaredProperty(subclassType, "Item"));

			var structType = typeof(AccessToolsStruct);
			Assert.NotNull(AccessTools.Property(structType, "Item"));
			Assert.NotNull(AccessTools.DeclaredProperty(structType, "Item"));

			var interfaceType = typeof(IAccessToolsType);
			Assert.NotNull(AccessTools.Property(interfaceType, "Item"));
			Assert.NotNull(AccessTools.DeclaredProperty(interfaceType, "Item"));
		}

		[Test]
		public void Test_AccessTools_Method1()
		{
			var type = typeof(AccessToolsClass);

			Assert.Null(AccessTools.Method("foo:bar"));
			Assert.Null(AccessTools.Method(type, null));
			Assert.Null(AccessTools.Method(null, "Method1"));
			Assert.Null(AccessTools.Method(type, "unknown"));

			var m1 = AccessTools.Method(type, "Method1");
			Assert.NotNull(m1);
			Assert.AreEqual(type, m1.DeclaringType);
			Assert.AreEqual("Method1", m1.Name);

			var m2 = AccessTools.Method("HarmonyLibTests.Assets.AccessToolsClass:Method1");
			Assert.NotNull(m2);
			Assert.AreEqual(type, m2.DeclaringType);
			Assert.AreEqual("Method1", m2.Name);

			var m3 = AccessTools.Method(type, "Method1", []);
			Assert.NotNull(m3);

			var m4 = AccessTools.Method(type, "SetField", [typeof(string)]);
			Assert.NotNull(m4);
		}

		[Test]
		public void Test_AccessTools_Method2()
		{
			var classType = typeof(AccessToolsClass);
			Assert.NotNull(AccessTools.Method(classType, "Method1"));
			Assert.NotNull(AccessTools.DeclaredMethod(classType, "Method1"));
			Assert.Null(AccessTools.Method(classType, "unknown"));
			Assert.Null(AccessTools.DeclaredMethod(classType, "unknown"));

			var subclassType = typeof(AccessToolsSubClass);
			Assert.NotNull(AccessTools.Method(subclassType, "Method1"));
			Assert.Null(AccessTools.DeclaredMethod(subclassType, "Method1"));
			Assert.Null(AccessTools.Method(subclassType, "unknown"));
			Assert.Null(AccessTools.DeclaredMethod(subclassType, "unknown"));

			var structType = typeof(AccessToolsStruct);
			Assert.NotNull(AccessTools.Method(structType, "Method1"));
			Assert.NotNull(AccessTools.DeclaredMethod(structType, "Method1"));
			Assert.Null(AccessTools.Method(structType, "unknown"));
			Assert.Null(AccessTools.DeclaredMethod(structType, "unknown"));

			var interfaceType = typeof(IAccessToolsType);
			Assert.NotNull(AccessTools.Method(interfaceType, "Method1"));
			Assert.NotNull(AccessTools.DeclaredMethod(interfaceType, "Method1"));
			Assert.Null(AccessTools.Method(interfaceType, "unknown"));
			Assert.Null(AccessTools.DeclaredMethod(interfaceType, "unknown"));
		}

		[Test]
		public void Test_AccessTools_InnerClass()
		{
			var type = typeof(AccessToolsClass);

			Assert.Null(AccessTools.Inner(null, null));
			Assert.Null(AccessTools.Inner(type, null));
			Assert.Null(AccessTools.Inner(null, "Inner"));
			Assert.Null(AccessTools.Inner(type, "unknown"));

			var cls = AccessTools.Inner(type, "Inner");
			Assert.NotNull(cls);
			Assert.AreEqual(type, cls.DeclaringType);
			Assert.AreEqual("Inner", cls.Name);
		}

		[Test]
		public void Test_AccessTools_GetTypes()
		{
			var empty = AccessTools.GetTypes(null);
			Assert.NotNull(empty);
			Assert.AreEqual(0, empty.Length);

			// typeof(null) is ambiguous and resolves for now to <object>. is this a problem?
			var types = AccessTools.GetTypes(["hi", 123, null, new Test_AccessTools()]);
			Assert.NotNull(types);
			Assert.AreEqual(4, types.Length);
			Assert.AreEqual(typeof(string), types[0]);
			Assert.AreEqual(typeof(int), types[1]);
			Assert.AreEqual(typeof(object), types[2]);
			Assert.AreEqual(typeof(Test_AccessTools), types[3]);
		}

		[Test]
		public void Test_AccessTools_GetDefaultValue()
		{
			Assert.AreEqual(null, AccessTools.GetDefaultValue(null));
			Assert.AreEqual((float)0, AccessTools.GetDefaultValue(typeof(float)));
			Assert.AreEqual(null, AccessTools.GetDefaultValue(typeof(string)));
			Assert.AreEqual(BindingFlags.Default, AccessTools.GetDefaultValue(typeof(BindingFlags)));
			Assert.AreEqual(null, AccessTools.GetDefaultValue(typeof(IEnumerable<bool>)));
			Assert.AreEqual(null, AccessTools.GetDefaultValue(typeof(void)));
		}

		[Test]
		public void Test_AccessTools_CreateInstance()
		{
			Assert.IsTrue(AccessTools.CreateInstance<AccessToolsCreateInstance.NoConstructor>().constructorCalled);
			Assert.IsFalse(AccessTools.CreateInstance<AccessToolsCreateInstance.OnlyNonParameterlessConstructor>().constructorCalled);
			Assert.IsTrue(AccessTools.CreateInstance<AccessToolsCreateInstance.PublicParameterlessConstructor>().constructorCalled);
			Assert.IsTrue(AccessTools.CreateInstance<AccessToolsCreateInstance.InternalParameterlessConstructor>().constructorCalled);
			var instruction = AccessTools.CreateInstance<CodeInstruction>();
			Assert.NotNull(instruction.labels);
			Assert.NotNull(instruction.blocks);
		}

		[Test]
		public void Test_AccessTools_TypeExtension_Description()
		{
			var types = new Type[] { typeof(string), typeof(int), null, typeof(void), typeof(Test_AccessTools) };
			Assert.AreEqual("(System.String, System.Int32, null, System.Void, HarmonyLibTests.Tools.Test_AccessTools)", types.Description());
		}

		[Test]
		public void Test_AccessTools_TypeExtension_Types()
		{
			// public static void Resize<T>(ref T[] array, int newSize);
			var method = typeof(Array).GetMethod("Resize");
			var pinfo = method.GetParameters();
			var types = pinfo.Types();

			Assert.NotNull(types);
			Assert.AreEqual(2, types.Length);
			Assert.AreEqual(pinfo[0].ParameterType, types[0]);
			Assert.AreEqual(pinfo[1].ParameterType, types[1]);
		}

		static readonly MethodInfo interfaceTest = typeof(IInterface).GetMethod("Test");
		static readonly MethodInfo baseTest = typeof(Base).GetMethod("Test");
		static readonly MethodInfo derivedTest = typeof(Derived).GetMethod("Test");
		static readonly MethodInfo structTest = typeof(Struct).GetMethod("Test");
		static readonly MethodInfo staticTest = typeof(AccessToolsMethodDelegate).GetMethod("Test");

		[Test]
		public void Test_AccessTools_MethodDelegate_ClosedInstanceDelegates()
		{
			var f = 789f;
			var baseInstance = new Base();
			var derivedInstance = new Derived();
			var structInstance = new Struct();
			Assert.AreEqual("base test 456 790 1", AccessTools.MethodDelegate<MethodDel>(baseTest, baseInstance, true, null)(456, ref f));
			Assert.AreEqual("base test 456 791 2", AccessTools.MethodDelegate<MethodDel>(baseTest, baseInstance, false, null)(456, ref f));
			Assert.AreEqual("derived test 456 792 1", AccessTools.MethodDelegate<MethodDel>(baseTest, derivedInstance, true, null)(456, ref f));
			Assert.AreEqual("base test 456 793 2", AccessTools.MethodDelegate<MethodDel>(baseTest, derivedInstance, false, null)(456, ref f));
			// derivedTest => baseTest automatically for virtual calls
			Assert.AreEqual("base test 456 794 3", AccessTools.MethodDelegate<MethodDel>(derivedTest, baseInstance, true, null)(456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<MethodDel>(derivedTest, baseInstance, false, null)(456, ref f));
			Assert.AreEqual("derived test 456 795 3", AccessTools.MethodDelegate<MethodDel>(derivedTest, derivedInstance, true, null)(456, ref f));
			Assert.AreEqual("derived test 456 796 4", AccessTools.MethodDelegate<MethodDel>(derivedTest, derivedInstance, false, null)(456, ref f));
			Assert.AreEqual("struct result 456 797 1", AccessTools.MethodDelegate<MethodDel>(structTest, structInstance, true, null)(456, ref f));
			Assert.AreEqual("struct result 456 798 1", AccessTools.MethodDelegate<MethodDel>(structTest, structInstance, false, null)(456, ref f));
		}

		[Test]
		public void Test_AccessTools_MethodDelegate_ClosedInstanceDelegates_InterfaceMethod()
		{
			var f = 789f;
			var baseInstance = new Base();
			var derivedInstance = new Derived();
			var structInstance = new Struct();
			Assert.AreEqual("base test 456 790 1", AccessTools.MethodDelegate<MethodDel>(interfaceTest, baseInstance, true, null)(456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<MethodDel>(interfaceTest, baseInstance, false, null)(456, ref f));
			Assert.AreEqual("derived test 456 791 1", AccessTools.MethodDelegate<MethodDel>(interfaceTest, derivedInstance, true, null)(456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<MethodDel>(interfaceTest, derivedInstance, false, null)(456, ref f));
			Assert.AreEqual("struct result 456 792 1", AccessTools.MethodDelegate<MethodDel>(interfaceTest, structInstance, true, null)(456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<MethodDel>(interfaceTest, structInstance, false, null)(456, ref f));
		}

		[Test]
		public void Test_AccessTools_MethodDelegate_OpenInstanceDelegates()
		{
			var f = 789f;
			var baseInstance = new Base();
			var derivedInstance = new Derived();
			var structInstance = new Struct();
			Assert.AreEqual("base test 456 790 1", AccessTools.MethodDelegate<OpenMethodDel<Base>>(baseTest, null, true, null)(baseInstance, 456, ref f));
			Assert.AreEqual("base test 456 791 2", AccessTools.MethodDelegate<OpenMethodDel<Base>>(baseTest, null, false, null)(baseInstance, 456, ref f));
			Assert.AreEqual("derived test 456 792 1", AccessTools.MethodDelegate<OpenMethodDel<Base>>(baseTest, null, true, null)(derivedInstance, 456, ref f));
			Assert.AreEqual("base test 456 793 2", AccessTools.MethodDelegate<OpenMethodDel<Base>>(baseTest, null, false, null)(derivedInstance, 456, ref f));
			// derivedTest => baseTest automatically for virtual calls
			Assert.AreEqual("base test 456 794 3", AccessTools.MethodDelegate<OpenMethodDel<Base>>(derivedTest, null, true, null)(baseInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<Base>>(derivedTest, null, false, null)(baseInstance, 456, ref f));
			Assert.AreEqual("derived test 456 795 3", AccessTools.MethodDelegate<OpenMethodDel<Base>>(derivedTest, null, true, null)(derivedInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<Base>>(derivedTest, null, false, null)(derivedInstance, 456, ref f));
			// AccessTools.MethodDelegate<OpenMethodDel<Derived>>(derivedTest)(baseInstance, 456, ref f); // expected compile error
			// AccessTools.MethodDelegate<OpenMethodDel<Derived>>(derivedTest, null, false)(baseInstance, 456, ref f); // expected compile error
			Assert.AreEqual("derived test 456 796 4", AccessTools.MethodDelegate<OpenMethodDel<Derived>>(derivedTest, null, true, null)(derivedInstance, 456, ref f));
			Assert.AreEqual("derived test 456 797 5", AccessTools.MethodDelegate<OpenMethodDel<Derived>>(derivedTest, null, false, null)(derivedInstance, 456, ref f));
			Assert.AreEqual("struct result 456 798 1", AccessTools.MethodDelegate<OpenMethodDel<Struct>>(structTest, null, true, null)(structInstance, 456, ref f));
			Assert.AreEqual("struct result 456 799 1", AccessTools.MethodDelegate<OpenMethodDel<Struct>>(structTest, null, false, null)(structInstance, 456, ref f));
		}

		[Test]
		public void Test_AccessTools_MethodDelegate_OpenInstanceDelegates_DelegateInterfaceInstanceType()
		{
			var f = 789f;
			var baseInstance = new Base();
			var derivedInstance = new Derived();
			var structInstance = new Struct();
			Assert.AreEqual("base test 456 790 1", AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(baseTest, null, true, null)(baseInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(baseTest, null, false, null)(baseInstance, 456, ref f));
			Assert.AreEqual("derived test 456 791 1", AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(baseTest, null, true, null)(derivedInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(baseTest, null, false, null)(derivedInstance, 456, ref f));
			Assert.AreEqual("base test 456 792 2", AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(derivedTest, null, true, null)(baseInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(derivedTest, null, false, null)(baseInstance, 456, ref f));
			Assert.AreEqual("derived test 456 793 2", AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(derivedTest, null, true, null)(derivedInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(derivedTest, null, false, null)(derivedInstance, 456, ref f));
			Assert.AreEqual("struct result 456 794 1", AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(structTest, null, true, null)(structInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(structTest, null, false, null)(structInstance, 456, ref f));
		}

		[Test]
		public void Test_AccessTools_MethodDelegate_OpenInstanceDelegates_InterfaceMethod()
		{
			var f = 789f;
			var baseInstance = new Base();
			var derivedInstance = new Derived();
			var structInstance = new Struct();
			Assert.AreEqual("base test 456 790 1", AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(interfaceTest, null, true, null)(baseInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(interfaceTest, null, false, null)(baseInstance, 456, ref f));
			Assert.AreEqual("derived test 456 791 1", AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(interfaceTest, null, true, null)(derivedInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(interfaceTest, null, false, null)(derivedInstance, 456, ref f));
			Assert.AreEqual("struct result 456 792 1", AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(interfaceTest, null, true, null)(structInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<IInterface>>(interfaceTest, null, false, null)(structInstance, 456, ref f));
			Assert.AreEqual("base test 456 793 2", AccessTools.MethodDelegate<OpenMethodDel<Base>>(interfaceTest, null, true, null)(baseInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<Base>>(interfaceTest, null, false, null)(baseInstance, 456, ref f));
			Assert.AreEqual("derived test 456 794 2", AccessTools.MethodDelegate<OpenMethodDel<Base>>(interfaceTest, null, true, null)(derivedInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<Base>>(interfaceTest, null, false, null)(derivedInstance, 456, ref f));
			// AccessTools.MethodDelegate<OpenMethodDel<Derived>>(interfaceTest, null, true)(baseInstance, 456, ref f)); // expected compile error
			// AccessTools.MethodDelegate<OpenMethodDel<Derived>>(interfaceTest, null, false)(baseInstance, 456, ref f)); // expected compile error
			Assert.AreEqual("derived test 456 795 3", AccessTools.MethodDelegate<OpenMethodDel<Derived>>(interfaceTest, null, true, null)(derivedInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<Derived>>(interfaceTest, null, false, null)(derivedInstance, 456, ref f));
			Assert.AreEqual("struct result 456 796 1", AccessTools.MethodDelegate<OpenMethodDel<Struct>>(interfaceTest, null, true, null)(structInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDel<Struct>>(interfaceTest, null, false, null)(structInstance, 456, ref f));
		}

		[Test]
		public void Test_AccessTools_MethodDelegate_UsesInvokeParametersForOpenStructs()
		{
			var compare = AccessTools.Method(typeof(int), nameof(int.CompareTo), [typeof(int)]);
			var byValue = AccessTools.MethodDelegate<Func<int, int, int>>(compare);
			Assert.AreEqual(1, byValue(5, 3));
			Assert.AreEqual(-1, byValue(3, 5));
			Assert.AreEqual(0, AccessTools.MethodDelegate<Func<int, object, int>>(compare)(3, 3));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<Func<int, long, int>>(compare));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<Func<string, int, int>>(compare));

			var method = AccessTools.Method(typeof(Struct), nameof(Struct.Test));
			var byRef = AccessTools.MethodDelegate<OpenMethodDelRefInstance<Struct>>(method);
			var instance = new Struct();
			var f = 2f;
			Assert.AreEqual("struct result 42 3 1", byRef(ref instance, 42, ref f));
			Assert.AreEqual(1, instance.x);
		}

		[Test]
		public void Test_AccessTools_MethodDelegate_OpenInstanceDelegates_Arg0ByRef()
		{
			// only applies to struct, since you want to mutate structs via ref
			var f = 789f;

			var structInstance = new Struct();
			// repeat for mutation
			Assert.AreEqual("struct result 456 790 1", AccessTools.MethodDelegate<OpenMethodDelRefInstance<Struct>>(structTest, null, false, delegateArgs: [typeof(Struct).MakeByRefType(), typeof(int), typeof(float).MakeByRefType()])(ref structInstance, 456, ref f));
			Assert.AreEqual("struct result 456 791 2", AccessTools.MethodDelegate<OpenMethodDelRefInstance<Struct>>(structTest, null, false, delegateArgs: [typeof(Struct).MakeByRefType(), typeof(int), typeof(float).MakeByRefType()])(ref structInstance, 456, ref f));
			Assert.AreEqual("struct result 456 792 3", AccessTools.MethodDelegate<OpenMethodDelRefInstance<Struct>>(structTest, null, false, delegateArgs: [typeof(Struct).MakeByRefType(), typeof(int), typeof(float).MakeByRefType()])(ref structInstance, 456, ref f));
		}

		[Test]
		public void Test_AccessTools_MethodDelegate_OpenInstanceDelegates_BoxedArgs()
		{
			var f = 789f;
			var baseInstance = new Base();
			var derivedInstance = new Derived();
			var structInstance = new Struct();
			var delegateArgs_IInterface = new Type[] { typeof(IInterface), typeof(object), typeof(float).MakeByRefType() };
			var delegateArgs_Base = new Type[] { typeof(Base), typeof(object), typeof(float).MakeByRefType() };
			var delegateArgs_Derived = new Type[] { typeof(Derived), typeof(object), typeof(float).MakeByRefType() };
			var delegateArgs_Struct = new Type[] { typeof(Struct), typeof(object), typeof(float).MakeByRefType() };
			// Assert.AreEqual("base test 456 790 1", AccessTools.MethodDelegate<OpenMethodDelBoxedArg<IInterface>>(interfaceTest, null, true, delegateArgs: delegateArgs_IInterface)(baseInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDelBoxedArg<IInterface>>(interfaceTest, null, false, delegateArgs: delegateArgs_IInterface)(baseInstance, 456, ref f));
			// Assert.AreEqual("derived test 456 791 1", AccessTools.MethodDelegate<OpenMethodDelBoxedArg<IInterface>>(interfaceTest, null, true, delegateArgs: delegateArgs_IInterface)(derivedInstance, 456, ref f));
			// _ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDelBoxedArg<IInterface>>(interfaceTest, null, false, delegateArgs: delegateArgs_IInterface)(derivedInstance, 456, ref f));
			// Assert.AreEqual("struct result 456 792 1", AccessTools.MethodDelegate<OpenMethodDelBoxedArg<IInterface>>(interfaceTest, null, true, delegateArgs: delegateArgs_IInterface)(structInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDelBoxedArg<IInterface>>(interfaceTest, null, false, delegateArgs: delegateArgs_IInterface)(structInstance, 456, ref f));
			// Assert.AreEqual("base test 456 793 2", AccessTools.MethodDelegate<OpenMethodDelBoxedArg<Base>>(interfaceTest, null, true, delegateArgs: delegateArgs_Base)(baseInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDelBoxedArg<Base>>(interfaceTest, null, false, delegateArgs: delegateArgs_Base)(baseInstance, 456, ref f));
			// Assert.AreEqual("derived test 456 794 2", AccessTools.MethodDelegate<OpenMethodDelBoxedArg<Base>>(interfaceTest, null, true, delegateArgs: delegateArgs_Base)(derivedInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDelBoxedArg<Base>>(interfaceTest, null, false, delegateArgs: delegateArgs_Base)(derivedInstance, 456, ref f));
			// AccessTools.MethodDelegate<OpenMethodDelBoxedArg<Derived>>(interfaceTest, null, true)(baseInstance, 456, ref f)); // expected compile error
			// AccessTools.MethodDelegate<OpenMethodDelBoxedArg<Derived>>(interfaceTest, null, false)(baseInstance, 456, ref f)); // expected compile error
			// Assert.AreEqual("derived test 456 795 3", AccessTools.MethodDelegate<OpenMethodDelBoxedArg<Derived>>(interfaceTest, null, true, delegateArgs: delegateArgs_Derived)(derivedInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDelBoxedArg<Derived>>(interfaceTest, null, false, delegateArgs: delegateArgs_Derived)(derivedInstance, 456, ref f));
			// Assert.AreEqual("struct result 456 796 1", AccessTools.MethodDelegate<OpenMethodDelBoxedArg<Struct>>(interfaceTest, null, true, delegateArgs: delegateArgs_Struct)(structInstance, 456, ref f));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<OpenMethodDelBoxedArg<Struct>>(interfaceTest, null, false, delegateArgs: delegateArgs_Struct)(structInstance, 456, ref f));
		}

		[Test]
		public void Test_AccessTools_MethodDelegate_StaticDelegates_InterfaceMethod()
		{
			var f = 789f;
			Assert.AreEqual("static test 456 790 1", AccessTools.MethodDelegate<MethodDel>(staticTest)(456, ref f));
			// instance and virtualCall args are ignored
			Assert.AreEqual("static test 456 791 2", AccessTools.MethodDelegate<MethodDel>(staticTest, new Base(), false, null)(456, ref f));
		}

		[Test]
		public void Test_AccessTools_MethodDelegate_InvalidDelegates()
		{
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<Action>(interfaceTest));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<Func<bool>>(baseTest));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<Action<string>>(derivedTest));
			_ = Assert.Throws<ArgumentException>(() => AccessTools.MethodDelegate<Func<int, float, string>>(structTest));
		}

		delegate string MethodDel(int n, ref float f);
		delegate string OpenMethodDel<T>(T instance, int n, ref float f);
		delegate string OpenMethodDelRefInstance<T>(ref T instance, int n, ref float f);
		delegate string OpenMethodDelBoxedArg<T>(T instance, object n, ref float f);

		delegate AccessToolsConstructorDelegate.Simple SimpleFactory();
		delegate AccessToolsConstructorDelegate.Simple SimpleArgsFactory(int value, string text);
		delegate AccessToolsConstructorDelegate.Simple PrivateSimpleFactory(int value);
		delegate AccessToolsConstructorDelegate.Struct StructFactory(int value, string text);
		delegate AccessToolsConstructorDelegate.RefConstructed RefFactory(ref int value, out string text);
		delegate AccessToolsConstructorDelegate.RefConstructed WrongRefFactory(int value, string text);
		delegate AccessToolsConstructorDelegate.RefConstructed WrongOutModifierFactory(out int value, out string text);
		delegate AccessToolsConstructorDelegate.InConstructed InFactory(in int value);
		delegate AccessToolsConstructorDelegate.InConstructed RefInFactory(ref int value);
		delegate AccessToolsConstructorDelegate.InConstructed WrongInModifierFactory(out int value);
		delegate AccessToolsConstructorDelegate.NullableConstructed NullableFactory(int? value);
		delegate AccessToolsConstructorDelegate.NullableConstructed NullableIntFactory(int value);
		delegate AccessToolsConstructorDelegate.Generic<T> GenericFactory<T>(int number, T item);
		delegate AccessToolsConstructorDelegate.Outer.Inner NestedFactory(string value);
		delegate AccessToolsConstructorDelegate.CovariantConstructed CovariantFactory(string value);
		delegate AccessToolsConstructorDelegate.RefConstructed WrongRefInModifierFactory(in int value, out string text);
		delegate AccessToolsConstructorDelegate.RefObjectConstructed WrongRefCovariantFactory(ref string value);
		delegate AccessToolsConstructorDelegate.BoxConstructed BoxedFactory(int value);
		delegate AccessToolsConstructorDelegate.UnboxConstructed UnboxedFactory(object value);
		delegate AccessToolsConstructorDelegate.UnboxConstructed UnboxedInterfaceFactory(IComparable value);
		delegate AccessToolsConstructorDelegate.Simple ObjectParamFactory(int value, object text);
		delegate AccessToolsConstructorDelegate.Simple WrongSecondParamFactory(int value, int text);
		delegate AccessToolsConstructorDelegate.Simple NumericParamFactory(long value, string text);
		delegate AccessToolsConstructorDelegate.Abstract AbstractFactory();
		delegate AccessToolsConstructorDelegate.StaticConstructed StaticFactory();
		delegate AccessToolsConstructorDelegate.VarArgsConstructor VarArgsFactory();
		delegate AccessToolsConstructorDelegate.BaseConstructed BaseFactory(int value);
		delegate object ObjectFactory();
		delegate object StructObjectFactory(int value, string text);
		delegate string InvalidReturnFactory();
		delegate AccessToolsConstructorDelegate.Simple WrongParamTypeFactory(string value, int text);
#if NETCOREAPP3_0_OR_GREATER
		delegate Span<int> SpanFactory(int[] values);
		delegate AccessToolsConstructorDelegate.RefStructBoxConstructed SpanBoxFactory(ReadOnlySpan<char> value);
		delegate AccessToolsConstructorDelegate.RefStructExactConstructed SpanExactFactory(ReadOnlySpan<char> value);
		delegate AccessToolsConstructorDelegate.RefStructExactConstructed ObjectToSpanFactory(object value);
#endif

		[Test]
		public void Test_AccessTools_ConstructorDelegate()
		{
			var defaultCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.Simple));
			Assert.NotNull(defaultCtor);
			var defaultFactory = AccessTools.ConstructorDelegate<SimpleFactory>(defaultCtor);
			var defaultInstance = defaultFactory();
			Assert.AreEqual(42, defaultInstance.Value);
			Assert.AreEqual("default", defaultInstance.Text);

			var argsCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.Simple), [typeof(int), typeof(string)]);
			Assert.NotNull(argsCtor);
			var argsFactory = AccessTools.ConstructorDelegate<SimpleArgsFactory>(argsCtor);
			var argsInstance = argsFactory(123, "hello");
			Assert.AreEqual(123, argsInstance.Value);
			Assert.AreEqual("hello", argsInstance.Text);

			var structCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.Struct), [typeof(int), typeof(string)]);
			Assert.NotNull(structCtor);
			var structFactory = AccessTools.ConstructorDelegate<StructFactory>(structCtor);
			var structInstance = structFactory(456, "struct");
			Assert.AreEqual(456, structInstance.Value);
			Assert.AreEqual("struct", structInstance.Text);

			var nullableCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.NullableConstructed), [typeof(int?)]);
			Assert.NotNull(nullableCtor);
			var nullableFactory = AccessTools.ConstructorDelegate<NullableFactory>(nullableCtor);
			Assert.AreEqual(123, nullableFactory(123).Value);
		}

		sealed class MarkerAttribute : Attribute
		{
			public static int Instances;
			public MarkerAttribute() => Instances++;
		}

		[Marker]
		readonly struct MarkedValue(int value)
		{
			public int Value => value;
		}

		[Test]
		public void Test_AccessTools_ConstructorDelegate_BoxingDoesNotInstantiateAttributes()
		{
			MarkerAttribute.Instances = 0;
			var create = AccessTools.ConstructorDelegate<Func<int, object>>(typeof(MarkedValue), [typeof(int)]);
			Assert.AreEqual(42, ((MarkedValue)create(42)).Value);
			Assert.AreEqual(0, MarkerAttribute.Instances);
		}

		[Test]
		public void Test_AccessTools_ConstructorDelegate_WiderReturnType()
		{
			var simpleCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.Simple));
			Assert.NotNull(simpleCtor);
			var objectFactory = AccessTools.ConstructorDelegate<ObjectFactory>(simpleCtor);
			var simple = objectFactory();
			Assert.IsInstanceOf<AccessToolsConstructorDelegate.Simple>(simple);
			Assert.AreEqual(42, ((AccessToolsConstructorDelegate.Simple)simple).Value);

			var structCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.Struct), [typeof(int), typeof(string)]);
			Assert.NotNull(structCtor);
			var structFactory = AccessTools.ConstructorDelegate<StructObjectFactory>(structCtor);
			var boxedStruct = structFactory(456, "boxed");
			Assert.IsInstanceOf<AccessToolsConstructorDelegate.Struct>(boxedStruct);
			var structInstance = (AccessToolsConstructorDelegate.Struct)boxedStruct;
			Assert.AreEqual(456, structInstance.Value);
			Assert.AreEqual("boxed", structInstance.Text);

			var derivedCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.DerivedConstructed), [typeof(int)]);
			Assert.NotNull(derivedCtor);
			var baseFactory = AccessTools.ConstructorDelegate<BaseFactory>(derivedCtor);
			Assert.AreEqual(789, baseFactory(789).Value);
		}

		[Test]
		public void Test_AccessTools_ConstructorDelegate_PrivateConstructor()
		{
			var ctor = AccessTools.DeclaredConstructor(typeof(AccessToolsConstructorDelegate.Simple), [typeof(int)]);
			Assert.NotNull(ctor);
			var factory = AccessTools.ConstructorDelegate<PrivateSimpleFactory>(ctor);
			var instance = factory(789);
			Assert.AreEqual(789, instance.Value);
			Assert.AreEqual("private", instance.Text);
		}

		[Test]
		public void Test_AccessTools_ConstructorDelegate_RefParameters()
		{
			var ctor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.RefConstructed),
				[typeof(int).MakeByRefType(), typeof(string).MakeByRefType()]);
			Assert.NotNull(ctor);
			var factory = AccessTools.ConstructorDelegate<RefFactory>(ctor);
			var value = 41;
			var instance = factory(ref value, out var text);
			Assert.AreEqual(42, value);
			Assert.AreEqual("value=42", text);
			Assert.AreEqual(42, instance.Value);
		}

		[Test]
		public void Test_AccessTools_ConstructorDelegate_InParameter()
		{
			var ctor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.InConstructed), [typeof(int).MakeByRefType()]);
			Assert.NotNull(ctor);
			var factory = AccessTools.ConstructorDelegate<InFactory>(ctor);
			var value = 321;
			var instance = factory(value);
			Assert.AreEqual(321, instance.Value);

			var refFactory = AccessTools.ConstructorDelegate<RefInFactory>(ctor);
			var refValue = 654;
			Assert.AreEqual(654, refFactory(ref refValue).Value);
		}

		[Test]
		public void Test_AccessTools_ConstructorDelegate_ConstructedGenericTypes()
		{
			var intCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.Generic<int>), [typeof(int), typeof(int)]);
			Assert.NotNull(intCtor);
			var intFactory = AccessTools.ConstructorDelegate<GenericFactory<int>>(intCtor);
			var intInstance = intFactory(123, 456);
			Assert.AreEqual(123, intInstance.Number);
			Assert.AreEqual(456, intInstance.Item);

			var stringCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.Generic<string>), [typeof(int), typeof(string)]);
			Assert.NotNull(stringCtor);
			var stringFactory = AccessTools.ConstructorDelegate<GenericFactory<string>>(stringCtor);
			var stringInstance = stringFactory(789, "generic");
			Assert.AreEqual(789, stringInstance.Number);
			Assert.AreEqual("generic", stringInstance.Item);
		}

		[Test]
		public void Test_AccessTools_ConstructorDelegate_NestedType()
		{
			var ctor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.Outer.Inner), [typeof(string)]);
			Assert.NotNull(ctor);
			var factory = AccessTools.ConstructorDelegate<NestedFactory>(ctor);
			var instance = factory("nested");
			Assert.AreEqual("nested", instance.Value);
		}

		[Test]
		public void Test_AccessTools_ConstructorDelegate_CovariantParameters()
		{
			var objectCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.CovariantConstructed), [typeof(object)]);
			Assert.NotNull(objectCtor);
			var objectFactory = AccessTools.ConstructorDelegate<CovariantFactory>(objectCtor);
			var objectInstance = objectFactory("covariant-object");
			Assert.AreEqual("covariant-object", objectInstance.Value);

			var enumerableCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.CovariantConstructed), [typeof(System.Collections.IEnumerable)]);
			Assert.NotNull(enumerableCtor);
			var enumerableFactory = AccessTools.ConstructorDelegate<CovariantFactory>(enumerableCtor);
			var enumerableInstance = enumerableFactory("covariant-interface");
			Assert.AreEqual("covariant-interface", enumerableInstance.Value);
		}

		[Test]
		public void Test_AccessTools_ConstructorDelegate_BoxingAndUnboxing()
		{
			var boxedObjectCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.BoxConstructed), [typeof(object)]);
			Assert.NotNull(boxedObjectCtor);
			var boxedObjectFactory = AccessTools.ConstructorDelegate<BoxedFactory>(boxedObjectCtor);
			var boxedObjectInstance = boxedObjectFactory(123);
			Assert.AreEqual(123, boxedObjectInstance.Value);

			var boxedInterfaceCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.BoxConstructed), [typeof(IComparable)]);
			Assert.NotNull(boxedInterfaceCtor);
			var boxedInterfaceFactory = AccessTools.ConstructorDelegate<BoxedFactory>(boxedInterfaceCtor);
			var boxedInterfaceInstance = boxedInterfaceFactory(456);
			Assert.AreEqual(456, boxedInterfaceInstance.Value);

			var unboxedCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.UnboxConstructed), [typeof(int)]);
			Assert.NotNull(unboxedCtor);
			var unboxedObjectFactory = AccessTools.ConstructorDelegate<UnboxedFactory>(unboxedCtor);
			Assert.AreEqual(789, unboxedObjectFactory(789).Value);
			_ = Assert.Throws<InvalidCastException>(() => unboxedObjectFactory("not an int"));

			var unboxedInterfaceFactory = AccessTools.ConstructorDelegate<UnboxedInterfaceFactory>(unboxedCtor);
			Assert.AreEqual(321, unboxedInterfaceFactory(321).Value);
		}

		[Test]
		public void Test_AccessTools_ConstructorDelegate_ReferenceCastParameter()
		{
			var ctor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.Simple), [typeof(int), typeof(string)]);
			Assert.NotNull(ctor);
			var factory = AccessTools.ConstructorDelegate<ObjectParamFactory>(ctor);
			var instance = factory(123, "cast");
			Assert.AreEqual(123, instance.Value);
			Assert.AreEqual("cast", instance.Text);
			_ = Assert.Throws<InvalidCastException>(() => factory(123, 456));
		}

		[Test]
		public void Test_AccessTools_ConstructorDelegate_InvalidArguments()
		{
			var ex = Assert.Throws<ArgumentNullException>(() => AccessTools.ConstructorDelegate<SimpleFactory>(null));
			Assert.AreEqual("ctor", ex.ParamName);

			var abstractCtor = AccessTools.DeclaredConstructor(typeof(AccessToolsConstructorDelegate.Abstract));
			Assert.NotNull(abstractCtor);
			var abstractEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<AbstractFactory>(abstractCtor));
			StringAssert.Contains("abstract type", abstractEx.Message);

			var staticCtor = typeof(AccessToolsConstructorDelegate.StaticConstructed).TypeInitializer;
			Assert.NotNull(staticCtor);
			var staticEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<StaticFactory>(staticCtor));
			StringAssert.Contains("static constructor", staticEx.Message);

			var varArgsCtor = typeof(AccessToolsConstructorDelegate.VarArgsConstructor).GetConstructors()[0];
			Assert.NotNull(varArgsCtor);
			var varArgsEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<VarArgsFactory>(varArgsCtor));
			StringAssert.Contains("varargs", varArgsEx.Message);

			var openGenericCtor = typeof(AccessToolsConstructorDelegate.Generic<>).GetConstructors()[0];
			Assert.NotNull(openGenericCtor);
			var openGenericEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<SimpleFactory>(openGenericCtor));
			StringAssert.Contains("generic constructor", openGenericEx.Message);

			var simpleCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.Simple));
			Assert.NotNull(simpleCtor);
			var returnTypeEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<InvalidReturnFactory>(simpleCtor));
			StringAssert.Contains("return type", returnTypeEx.Message);

			var argsCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.Simple), [typeof(int), typeof(string)]);
			Assert.NotNull(argsCtor);
			var paramCountEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<SimpleFactory>(argsCtor));
			StringAssert.Contains("parameters", paramCountEx.Message);
			var paramTypeEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<WrongParamTypeFactory>(argsCtor));
			StringAssert.Contains("parameter 0", paramTypeEx.Message);
			var secondParamTypeEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<WrongSecondParamFactory>(argsCtor));
			StringAssert.Contains("parameter 1", secondParamTypeEx.Message);
			var numericParamEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<NumericParamFactory>(argsCtor));
			StringAssert.Contains("parameter 0", numericParamEx.Message);

			var nullableCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.NullableConstructed), [typeof(int?)]);
			Assert.NotNull(nullableCtor);
			var nullableParamEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<NullableIntFactory>(nullableCtor));
			StringAssert.Contains("parameter 0", nullableParamEx.Message);

			var refObjectCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.RefObjectConstructed), [typeof(object).MakeByRefType()]);
			Assert.NotNull(refObjectCtor);
			_ = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<WrongRefCovariantFactory>(refObjectCtor));

			var refCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.RefConstructed),
				[typeof(int).MakeByRefType(), typeof(string).MakeByRefType()]);
			Assert.NotNull(refCtor);
			var refTypeEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<WrongRefFactory>(refCtor));
			StringAssert.Contains("parameter 0", refTypeEx.Message);
			var outModifierEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<WrongOutModifierFactory>(refCtor));
			StringAssert.Contains("modifier", outModifierEx.Message);
			var refInModifierEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<WrongRefInModifierFactory>(refCtor));
			StringAssert.Contains("modifier", refInModifierEx.Message);

			var inCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.InConstructed), [typeof(int).MakeByRefType()]);
			Assert.NotNull(inCtor);
			var inModifierEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<WrongInModifierFactory>(inCtor));
			StringAssert.Contains("modifier", inModifierEx.Message);

			var delegateWithoutInvokeEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<Delegate>(simpleCtor));
			StringAssert.Contains("Invoke", delegateWithoutInvokeEx.Message);
		}

#if NETCOREAPP3_0_OR_GREATER
		[Test]
		public void Test_AccessTools_ConstructorDelegate_RefStructs()
		{
			var createSpan = AccessTools.ConstructorDelegate<SpanFactory>(typeof(Span<int>), [typeof(int[])]);
			Assert.AreEqual(42, createSpan([42])[0]);

			var spanReturnEx = Assert.Throws<ArgumentException>(() =>
				AccessTools.ConstructorDelegate<Func<int[], object>>(typeof(Span<int>), [typeof(int[])]));
			StringAssert.Contains("box", spanReturnEx.Message);

			var boxCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.RefStructBoxConstructed), [typeof(object)]);
			Assert.NotNull(boxCtor);
			var spanParamEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<SpanBoxFactory>(boxCtor));
			StringAssert.Contains("box", spanParamEx.Message);

			var unboxCtor = AccessTools.Constructor(typeof(AccessToolsConstructorDelegate.RefStructExactConstructed), [typeof(ReadOnlySpan<char>)]);
			Assert.NotNull(unboxCtor);
			var objectParamEx = Assert.Throws<ArgumentException>(() => AccessTools.ConstructorDelegate<ObjectToSpanFactory>(unboxCtor));
			StringAssert.Contains("unbox", objectParamEx.Message);

			var exactFactory = AccessTools.ConstructorDelegate<SpanExactFactory>(unboxCtor);
			ReadOnlySpan<char> text = "exact";
			Assert.AreEqual(5, exactFactory(text).Length);
		}
#endif

		[Test]
		public void Test_AccessTools_ConstructorDelegate_ByType()
		{
			var factory = AccessTools.ConstructorDelegate<SimpleArgsFactory>(typeof(AccessToolsConstructorDelegate.Simple), [typeof(int), typeof(string)]);
			var instance = factory(123, "by-type");
			Assert.AreEqual(123, instance.Value);
			Assert.AreEqual("by-type", instance.Text);

			var defaultFactory = AccessTools.ConstructorDelegate<SimpleFactory>(typeof(AccessToolsConstructorDelegate.Simple));
			Assert.AreEqual(42, defaultFactory().Value);

			var missingEx = Assert.Throws<ArgumentNullException>(() =>
				AccessTools.ConstructorDelegate<SimpleFactory>(typeof(AccessToolsConstructorDelegate.Simple), [typeof(Guid)]));
			Assert.AreEqual("ctor", missingEx.ParamName);
		}

		[Test]
		public void Test_AccessTools_HarmonyDelegate()
		{
			var someMethod = AccessTools.HarmonyDelegate<AccessToolsHarmonyDelegate.FooSomeMethod>();
			var foo = new AccessToolsHarmonyDelegate.Foo();
			Assert.AreEqual("[test]", someMethod(foo, "test"));
		}

		// Platform Tests sets HARMONY_EXPECTED_RUNTIME for each lane from the runtime that lane starts.
		// The earlier detection reported .NET Framework on .NET Core 3.x, .NET 5 and .NET 6, and never reported .NET Core.
		[Test]
		public void Test_AccessTools_runtime_detection_matches_the_platform()
		{
			var expected = Environment.GetEnvironmentVariable("HARMONY_EXPECTED_RUNTIME");
			if (string.IsNullOrEmpty(expected))
			{
				if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true")
					Assert.Fail("This CI lane must set HARMONY_EXPECTED_RUNTIME to netcore, netframework or mono.");
#if NETCOREAPP
				expected = "netcore";
#else
				expected = Type.GetType("Mono.Runtime") is null ? "netframework" : "mono";
#endif
			}
			Assert.That(expected, Is.AnyOf("netcore", "netframework", "mono"));
			var platform = $"{expected} expected, running {Environment.Version} with {typeof(object).Assembly.GetName().Name}";
			Assert.That(AccessTools.IsMonoRuntime, Is.EqualTo(expected == "mono"), platform);
			Assert.That(AccessTools.IsNetFrameworkRuntime, Is.EqualTo(expected == "netframework"), platform);
			Assert.That(AccessTools.IsNetCoreRuntime, Is.EqualTo(expected == "netcore"), platform);
		}
	}
}

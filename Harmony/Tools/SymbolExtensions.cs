using System;
using System.Linq.Expressions;
using System.Reflection;

#nullable enable annotations

namespace HarmonyLib
{
	/// <summary>A helper class to retrieve reflection info for methods, fields, properties and constructors</summary>
	/// 
	public static class SymbolExtensions
	{
		/// <summary>Given a lambda expression that calls a method, returns the method info</summary>
		/// <param name="expression">The lambda expression using the method</param>
		/// <returns>The method in the lambda expression</returns>
		///
		public static MethodInfo GetMethodInfo(Expression<Action> expression) => GetMethodInfo((LambdaExpression)expression);

		/// <summary>Given a lambda expression that calls a method, returns the method info</summary>
		/// <typeparam name="T">The generic type</typeparam>
		/// <param name="expression">The lambda expression using the method</param>
		/// <returns>The method in the lambda expression</returns>
		///
		public static MethodInfo GetMethodInfo<T>(Expression<Action<T>> expression) => GetMethodInfo((LambdaExpression)expression);

		/// <summary>Given a lambda expression that calls a method, returns the method info</summary>
		/// <typeparam name="T">The generic type</typeparam>
		/// <typeparam name="TResult">The generic result type</typeparam>
		/// <param name="expression">The lambda expression using the method</param>
		/// <returns>The method in the lambda expression</returns>
		///
		public static MethodInfo GetMethodInfo<T, TResult>(Expression<Func<T, TResult>> expression) => GetMethodInfo((LambdaExpression)expression);

		/// <summary>Given a lambda expression that calls a method, returns the method info</summary>
		/// <param name="expression">The lambda expression using the method</param>
		/// <returns>The method in the lambda expression</returns>
		///
		public static MethodInfo GetMethodInfo(LambdaExpression expression)
		{
			var outermostExpression = expression.Body as MethodCallExpression;

			if (outermostExpression is null)
			{
				if (expression.Body is UnaryExpression ue && ue.Operand is MethodCallExpression me && me.Object is System.Linq.Expressions.ConstantExpression ce && ce.Value is MethodInfo mi)
					return mi;
				throw new ArgumentException("Invalid Expression. Expression should consist of a Method call only.");
			}

			var method = outermostExpression.Method;
			if (method is null)
				throw new Exception($"Cannot find method for expression {expression}");

			return method;
		}

		/// <summary>Given a lambda expression that accesses a field, returns the field info</summary>
		/// <typeparam name="T">The generic field type</typeparam>
		/// <param name="expression">The lambda expression using the field</param>
		/// <returns>The field in the lambda expression</returns>
		///
		public static FieldInfo GetFieldInfo<T>(Expression<Func<T>> expression) => GetFieldInfo((LambdaExpression)expression);

		/// <summary>Given a lambda expression that accesses a field, returns the field info</summary>
		/// <param name="expression">The lambda expression using the field</param>
		/// <returns>The field in the lambda expression</returns>
		///
		public static FieldInfo GetFieldInfo(LambdaExpression expression)
		{
			if (Body(expression) is MemberExpression { Member: FieldInfo field })
				return field;
			throw new ArgumentException("Invalid Expression. Expression should consist of a field access only.", nameof(expression));
		}

		/// <summary>Returns the property or indexer read by a lambda</summary>
		/// <typeparam name="T">The result type</typeparam>
		/// <param name="expression">The lambda that selects the property or indexer</param>
		/// <returns>The selected property</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression does not read a property or indexer.</exception>
		///
		public static PropertyInfo GetPropertyInfo<T>(Expression<Func<T>> expression) => GetPropertyInfo((LambdaExpression)expression);

		/// <summary>Returns the property or indexer read by a lambda</summary>
		/// <typeparam name="T">The lambda parameter type</typeparam>
		/// <typeparam name="TResult">The result type</typeparam>
		/// <param name="expression">The lambda that selects the property or indexer</param>
		/// <returns>The selected property</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression does not read a property or indexer.</exception>
		///
		public static PropertyInfo GetPropertyInfoFor<T, TResult>(Expression<Func<T, TResult>> expression) => GetPropertyInfo((LambdaExpression)expression);

		/// <summary>Returns the property or indexer for a mod compiled with Harmony 3.0.0-rc.12</summary>
		/// <typeparam name="T">The lambda parameter type</typeparam>
		/// <typeparam name="TResult">The result type</typeparam>
		/// <param name="expression">The lambda that selects the property or indexer</param>
		/// <returns>The selected property</returns>
		/// <remarks>In rc.12 the compiler could silently select this overload when you recompiled an existing mod</remarks>
		///
		[Obsolete("Use GetPropertyInfoFor<T, TResult>(expression) or cast the expression to LambdaExpression to call GetPropertyInfo on earlier versions.", true)]
		public static PropertyInfo GetPropertyInfo<T, TResult>(Expression<Func<T, TResult>> expression) => GetPropertyInfoFor(expression);

		/// <summary>Returns the property or indexer read by a lambda</summary>
		/// <param name="expression">The lambda that selects the property or indexer</param>
		/// <returns>The selected property</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression does not read a property or indexer.</exception>
		///
		public static PropertyInfo GetPropertyInfo(LambdaExpression expression)
		{
			switch (Body(expression))
			{
				case MemberExpression { Member: PropertyInfo property }:
					return property;
#if !NET35
				case IndexExpression { Indexer: PropertyInfo indexer }:
					return indexer;
#endif
				// C# represents an indexer read as a call to its getter.
				case MethodCallExpression { Method: { IsSpecialName: true, DeclaringType: Type type } method }:
					var getter = method.GetDeclaredMember();
					foreach (var candidate in type.GetProperties(AccessTools.allDeclared))
						if (candidate.GetGetMethod(true) == getter && candidate.GetIndexParameters().Length != 0)
							return candidate;
					break;
			}
			throw new ArgumentException("Expected a property or indexer access.", nameof(expression));
		}

		/// <summary>Returns the getter of a property or indexer</summary>
		/// <typeparam name="T">The result type</typeparam>
		/// <param name="expression">The lambda that selects the property or indexer</param>
		/// <returns>The getter, including a non-public getter</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression does not select a property or indexer with a getter.</exception>
		///
		public static MethodInfo GetPropertyGetter<T>(Expression<Func<T>> expression) => GetPropertyGetter((LambdaExpression)expression);

		/// <summary>Returns the getter of a property or indexer</summary>
		/// <typeparam name="T">The lambda parameter type</typeparam>
		/// <typeparam name="TResult">The result type</typeparam>
		/// <param name="expression">The lambda that selects the property or indexer</param>
		/// <returns>The getter, including a non-public getter</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression does not select a property or indexer with a getter.</exception>
		///
		public static MethodInfo GetPropertyGetter<T, TResult>(Expression<Func<T, TResult>> expression) => GetPropertyGetter((LambdaExpression)expression);

		/// <summary>Returns the getter of a property or indexer</summary>
		/// <param name="expression">The lambda that selects the property or indexer</param>
		/// <returns>The getter, including a non-public getter</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression does not select a property or indexer with a getter.</exception>
		///
		public static MethodInfo GetPropertyGetter(LambdaExpression expression)
			=> PropertyAccessor(GetPropertyInfo(expression), getter: true);

		/// <summary>Returns the setter of a property or indexer</summary>
		/// <typeparam name="T">The result type</typeparam>
		/// <param name="expression">The lambda that selects the property or indexer</param>
		/// <returns>The setter, including a non-public setter</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression does not select a property or indexer with a setter.</exception>
		///
		public static MethodInfo GetPropertySetter<T>(Expression<Func<T>> expression) => GetPropertySetter((LambdaExpression)expression);

		/// <summary>Returns the setter of a property or indexer</summary>
		/// <typeparam name="T">The lambda parameter type</typeparam>
		/// <typeparam name="TResult">The result type</typeparam>
		/// <param name="expression">The lambda that selects the property or indexer</param>
		/// <returns>The setter, including a non-public setter</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression does not select a property or indexer with a setter.</exception>
		///
		public static MethodInfo GetPropertySetter<T, TResult>(Expression<Func<T, TResult>> expression) => GetPropertySetter((LambdaExpression)expression);

		/// <summary>Returns the setter of a property or indexer</summary>
		/// <param name="expression">The lambda that selects the property or indexer</param>
		/// <returns>The setter, including a non-public setter</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression does not select a property or indexer with a setter.</exception>
		///
		public static MethodInfo GetPropertySetter(LambdaExpression expression)
			=> PropertyAccessor(GetPropertyInfo(expression), getter: false);

		/// <summary>Returns the constructor called by a lambda</summary>
		/// <typeparam name="T">The result type</typeparam>
		/// <param name="expression">The lambda that selects the constructor</param>
		/// <returns>The selected constructor</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression is not a direct call to a declared constructor.</exception>
		///
		public static ConstructorInfo GetConstructorInfo<T>(Expression<Func<T>> expression) => GetConstructorInfo((LambdaExpression)expression);

		/// <summary>Returns the constructor called by a lambda</summary>
		/// <typeparam name="T">The lambda parameter type</typeparam>
		/// <typeparam name="TResult">The result type</typeparam>
		/// <param name="expression">The lambda that selects the constructor</param>
		/// <returns>The selected constructor</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression is not a direct call to a declared constructor.</exception>
		///
		public static ConstructorInfo GetConstructorInfo<T, TResult>(Expression<Func<T, TResult>> expression) => GetConstructorInfo((LambdaExpression)expression);

		/// <summary>Returns the constructor called by a lambda</summary>
		/// <param name="expression">The lambda that selects the constructor</param>
		/// <returns>The selected constructor</returns>
		/// <exception cref="ArgumentNullException">The expression is null</exception>
		/// <exception cref="ArgumentException">The expression is not a direct call to a declared constructor.</exception>
		///
		public static ConstructorInfo GetConstructorInfo(LambdaExpression expression)
		{
			if (Body(expression) is NewExpression { Constructor: ConstructorInfo constructor })
				return constructor;
			throw new ArgumentException("Expected a direct call to a declared constructor.", nameof(expression));
		}

		internal static MethodInfo PropertyAccessor(PropertyInfo property, bool getter)
		{
			if (property is null)
				throw new ArgumentNullException(nameof(property));
			var accessor = getter ? property.GetGetMethod(true) : property.GetSetMethod(true);
			if (accessor is null)
				throw new ArgumentException($"Property {property.DeclaringType?.FullName}.{property.Name} has no {(getter ? "getter" : "setter")}", nameof(property));
			// Instruction operands come from the declaring type. An accessor found through a derived type would not compare equal.
			return accessor.GetDeclaredMember();
		}

		static Expression Body(LambdaExpression expression)
		{
			if (expression is null)
				throw new ArgumentNullException(nameof(expression));

			var body = expression.Body;
			while (body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } unaryExpression)
				body = unaryExpression.Operand;
			return body;
		}
	}
}

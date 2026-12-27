using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;

namespace Hector.Reflection
{
    //credits: https://stackoverflow.com/questions/4432026/activator-createinstance-performance-alternative
    //credits: https://stackoverflow.com/questions/26477540/creating-a-dynamicmethod-to-invoke-a-constructor

    public delegate object ObjectConstructor();

    public class ObjectActivator
    {
        public static T CreateInstanceIL<T>() =>
            (T)CreateILConstructorDelegate<T>()();

        public static object CreateInstanceIL(Type type) =>
            CreateILConstructorDelegate(type)();

        public static ObjectConstructor CreateILConstructorDelegate<T>() =>
            CreateILConstructorDelegate(typeof(T));

        public static ObjectConstructor CreateILConstructorDelegate(Type type)
        {
            ConstructorInfo emptyConstructor =
                type.GetConstructor(Type.EmptyTypes)
                ?? throw new NotSupportedException($"No parameterless constructor found for type {type.FullName}");

            DynamicMethod dynamicMethod = new("CreateInstance", typeof(object), Type.EmptyTypes, type, true);
            ILGenerator ilGenerator = dynamicMethod.GetILGenerator();
            ilGenerator.Emit(OpCodes.Newobj, emptyConstructor);

            if (type.IsValueType)
            {
                ilGenerator.Emit(OpCodes.Box, type);
            }

            ilGenerator.Emit(OpCodes.Ret);
            return (ObjectConstructor)dynamicMethod.CreateDelegate(typeof(ObjectConstructor));
        }

        public static T CreateInstanceExpression<T>() =>
            (T)CreateExpressionConstructorDelegate<T>()();

        public static object CreateInstanceExpression(Type type) =>
            CreateExpressionConstructorDelegate(type)();

        public static Func<object> CreateExpressionConstructorDelegate<T>() =>
            CreateExpressionConstructorDelegate(typeof(T));

        public static Func<object> CreateExpressionConstructorDelegate(Type type)
        {
            ConstructorInfo emptyConstructor =
                type.GetConstructor(Type.EmptyTypes)
                ?? throw new NotSupportedException($"No parameterless constructor found for type {type.FullName}");

            NewExpression newExpr = Expression.New(emptyConstructor);
            Expression<Func<object>> lambdaExpr = Expression.Lambda<Func<object>>(Expression.Convert(newExpr, typeof(object)));
            Func<object> func = lambdaExpr.Compile();
            return func;
        }

        public static object? CreateInstance(Type type, object[] args) =>
            CreateDynamicConstructor(type).Invoke(null, args);

        public static object? CreateInstance(Type type, Type[] parameterTypes, object[] args) =>
            CreateDynamicConstructor(type, parameterTypes).Invoke(null, args);

        public static Func<object[], object> CreateConstructorDelegate(Type type) =>
            CreateConstructorDelegate(type, GetSingleConstructor(type));

        public static Func<object[], object> CreateConstructorDelegate(Type type, Type[] parameterTypes) =>
            CreateConstructorDelegate(type, GetConstructorBySignature(type, parameterTypes));

        public static DynamicMethod CreateDynamicConstructor(Type type) =>
            CreateDynamicConstructor(type, GetSingleConstructor(type));

        public static DynamicMethod CreateDynamicConstructor(Type type, Type[] parameterTypes) =>
            CreateDynamicConstructor(type, GetConstructorBySignature(type, parameterTypes));

        private static ConstructorInfo GetSingleConstructor(Type type)
        {
            ConstructorInfo[] constructors = type.GetConstructors();

            if (constructors.Length != 1)
            {
                throw new NotSupportedException(
                    $"Type {type.FullName} must have exactly one public constructor, found {constructors.Length}: choose one by passing its parameter types");
            }

            return constructors[0];
        }

        private static ConstructorInfo GetConstructorBySignature(Type type, Type[] parameterTypes) =>
            type.GetConstructor(BindingFlags.Public | BindingFlags.Instance, null, parameterTypes, null)
            ?? throw new NotSupportedException($"No public constructor of type {type.FullName} matches the parameter types ({string.Join(", ", parameterTypes.Select(x => x.Name))})");

        private static Func<object[], object> CreateConstructorDelegate(Type type, ConstructorInfo constructor)
        {
            ParameterInfo[] parameters = constructor.GetParameters();

            DynamicMethod dynamicMethod = new($"{type.FullName}_Create", typeof(object), [typeof(object[])], type, true);
            ILGenerator ilGenerator = dynamicMethod.GetILGenerator();

            for (int i = 0; i < parameters.Length; ++i)
            {
                Type paramType = parameters[i].ParameterType;

                ilGenerator.Emit(OpCodes.Ldarg_0);
                ilGenerator.Emit(OpCodes.Ldc_I4, i);
                ilGenerator.Emit(OpCodes.Ldelem_Ref);
                ilGenerator.Emit(paramType.IsValueType ? OpCodes.Unbox_Any : OpCodes.Castclass, paramType);
            }

            ilGenerator.Emit(OpCodes.Newobj, constructor);

            if (type.IsValueType)
            {
                ilGenerator.Emit(OpCodes.Box, type);
            }

            ilGenerator.Emit(OpCodes.Ret);

            return (Func<object[], object>)dynamicMethod.CreateDelegate(typeof(Func<object[], object>));
        }

        private static DynamicMethod CreateDynamicConstructor(Type type, ConstructorInfo constructor)
        {
            ParameterInfo[] parameters = constructor.GetParameters();
            Type[] argTypes = parameters.Select(x => x.ParameterType).ToArray();

            DynamicMethod dynamicMethod = new($"{type.FullName}_Create", type, argTypes, typeof(ObjectActivator), true);
            ILGenerator ilGenerator = dynamicMethod.GetILGenerator();

            for (int i = 0; i < parameters.Length; ++i)
            {
                ilGenerator.Emit(OpCodes.Ldarg, (short)i);
            }

            ilGenerator.Emit(OpCodes.Newobj, constructor);
            ilGenerator.Emit(OpCodes.Ret);

            return dynamicMethod;
        }
    }
}

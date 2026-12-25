using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;

namespace Hector.DependencyInjection
{
    public static class OptionsDIExtensions
    {
        public static T? GetOption<T>(this IConfiguration configuration, string? sectionName = null) =>
            configuration
                .GetSection(sectionName.ToNullIfBlank() ?? typeof(T).Name)
                .Get<T>();

        public static T? GetOption<T>(this IServiceProvider provider, string? sectionName = null) =>
            provider
                .GetRequiredService<IConfiguration>()
                .GetOption<T>(sectionName);

        public static T GetRequiredOption<T>(this IConfiguration configuration, string? sectionName = null)
        {
            string name = sectionName.ToNullIfBlank() ?? typeof(T).Name;
            IConfigurationSection section = configuration.GetSection(name);

            return section.Exists()
                ? section.Get<T>().GetNonNullOrThrow(() => string.IsNullOrEmpty(section.Value)
                    ? MissingSectionException(name)
                    : UnbindableSectionException(name, typeof(T)))
                : throw MissingSectionException(name);
        }

        public static T GetRequiredOption<T>(this IServiceProvider provider, string? sectionName = null) =>
            provider
                .GetRequiredService<IConfiguration>()
                .GetRequiredOption<T>(sectionName);

        private static InvalidOperationException MissingSectionException(string sectionName) =>
            new($"Configuration section '{sectionName}' is missing or empty.");

        private static InvalidOperationException UnbindableSectionException(string sectionName, Type targetType) =>
            new($"Configuration section '{sectionName}' exists but cannot be bound to '{targetType.Name}'.");

        public static IServiceCollection AddSingletonOption<T>(this IServiceCollection services, string? sectionName = null) where T : class =>
            services.AddSingleton(provider => provider.GetRequiredOption<T>(sectionName));

        public static IServiceCollection AddSingletonOption<TService, TImplementation>(this IServiceCollection services, string? sectionName = null)
            where TService : class
            where TImplementation : class, TService =>
            services
                .AddSingleton<TService>(provider => provider.GetRequiredOption<TImplementation>(sectionName));

    }
}
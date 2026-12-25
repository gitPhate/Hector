using System;
using System.Collections.Generic;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hector.DependencyInjection.Tests
{
    public class OptionsDIExtensionsTests
    {
        private static IConfiguration CreateConfiguration(Dictionary<string, string?> values) =>
            new ConfigurationBuilder()
                .AddInMemoryCollection(values)
                .Build();

        private static ServiceProvider CreateProvider(IConfiguration configuration)
        {
            ServiceCollection services = new();
            services.AddSingleton<IConfiguration>(configuration);
            return services.BuildServiceProvider();
        }

        public class ServerOptions
        {
            public string Host { get; set; } = string.Empty;
            public int Port { get; set; }
        }

        public class GenericOptions<T>
        {
            public T? Value { get; set; }
        }

        public interface IGreeter
        {
            string Message { get; }
        }

        public class Greeter : IGreeter
        {
            public string Message { get; set; } = string.Empty;
        }

        // GetOption<T>(IConfiguration)

        [Fact]
        public void GetOption_NoSectionName_BindsSectionNamedAfterType()
        {
            IConfiguration configuration = CreateConfiguration(new()
            {
                ["ServerOptions:Host"] = "localhost",
                ["ServerOptions:Port"] = "8080",
            });

            ServerOptions? options = configuration.GetOption<ServerOptions>();

            options.Should().BeEquivalentTo(new ServerOptions { Host = "localhost", Port = 8080 });
        }

        [Fact]
        public void GetOption_ExplicitSectionName_BindsThatSection()
        {
            IConfiguration configuration = CreateConfiguration(new()
            {
                ["Custom:Host"] = "localhost",
                ["Custom:Port"] = "9000",
            });

            ServerOptions? options = configuration.GetOption<ServerOptions>("Custom");

            options.Should().BeEquivalentTo(new ServerOptions { Host = "localhost", Port = 9000 });
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void GetOption_BlankSectionName_FallsBackToTypeName(string sectionName)
        {
            IConfiguration configuration = CreateConfiguration(new()
            {
                ["ServerOptions:Port"] = "8080",
            });

            ServerOptions? options = configuration.GetOption<ServerOptions>(sectionName);

            options.Should().BeEquivalentTo(new ServerOptions { Port = 8080 });
        }

        [Fact]
        public void GetOption_MissingClassSection_ReturnsNull()
        {
            IConfiguration configuration = CreateConfiguration(new());

            ServerOptions? options = configuration.GetOption<ServerOptions>();

            options.Should().BeNull();
        }

        [Fact]
        public void GetOption_MissingValueSection_ReturnsDefault()
        {
            IConfiguration configuration = CreateConfiguration(new());

            int port = configuration.GetOption<int>("Port");

            port.Should().Be(default(int));
        }

        // GetOption<T>(IServiceProvider)

        [Fact]
        public void GetOption_ProviderNoSectionName_BindsSectionNamedAfterType()
        {
            using ServiceProvider provider = CreateProvider(CreateConfiguration(new()
            {
                ["ServerOptions:Host"] = "localhost",
                ["ServerOptions:Port"] = "8080",
            }));

            ServerOptions? options = provider.GetOption<ServerOptions>();

            options.Should().BeEquivalentTo(new ServerOptions { Host = "localhost", Port = 8080 });
        }

        [Fact]
        public void GetOption_ProviderExplicitSectionName_BindsThatSection()
        {
            using ServiceProvider provider = CreateProvider(CreateConfiguration(new()
            {
                ["Custom:Host"] = "localhost",
                ["Custom:Port"] = "9000",
            }));

            ServerOptions? options = provider.GetOption<ServerOptions>("Custom");

            options.Should().BeEquivalentTo(new ServerOptions { Host = "localhost", Port = 9000 });
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public void GetOption_ProviderBlankSectionName_FallsBackToTypeName(string sectionName)
        {
            using ServiceProvider provider = CreateProvider(CreateConfiguration(new()
            {
                ["ServerOptions:Port"] = "8080",
            }));

            ServerOptions? options = provider.GetOption<ServerOptions>(sectionName);

            options.Should().BeEquivalentTo(new ServerOptions { Port = 8080 });
        }

        [Fact]
        public void GetOption_ProviderMissingClassSection_ReturnsNull()
        {
            using ServiceProvider provider = CreateProvider(CreateConfiguration(new()));

            ServerOptions? options = provider.GetOption<ServerOptions>();

            options.Should().BeNull();
        }

        [Fact]
        public void GetOption_ProviderMissingValueSection_ReturnsDefault()
        {
            using ServiceProvider provider = CreateProvider(CreateConfiguration(new()));

            int port = provider.GetOption<int>("Port");

            port.Should().Be(default(int));
        }

        [Fact]
        public void GetOption_ProviderWithoutConfiguration_ThrowsInvalidOperationException()
        {
            using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();

            Action act = () => provider.GetOption<ServerOptions>();

            act.Should().Throw<InvalidOperationException>();
        }

        [Fact]
        public void GetRequiredOption_ProviderWithoutConfiguration_ThrowsInvalidOperationException()
        {
            using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();

            Action act = () => provider.GetRequiredOption<ServerOptions>();

            act.Should().Throw<InvalidOperationException>();
        }

        // GetRequiredOption<T>

        [Fact]
        public void GetRequiredOption_ExistingSection_ReturnsBoundObject()
        {
            IConfiguration configuration = CreateConfiguration(new()
            {
                ["ServerOptions:Host"] = "localhost",
                ["ServerOptions:Port"] = "8080",
            });

            ServerOptions options = configuration.GetRequiredOption<ServerOptions>();

            options.Should().BeEquivalentTo(new ServerOptions { Host = "localhost", Port = 8080 });
        }

        [Fact]
        public void GetRequiredOption_ExistingScalarSection_ReturnsValue()
        {
            IConfiguration configuration = CreateConfiguration(new()
            {
                ["Port"] = "8080",
            });

            int port = configuration.GetRequiredOption<int>("Port");

            port.Should().Be(8080);
        }

        [Fact]
        public void GetRequiredOption_ProviderExistingSection_ReturnsBoundObject()
        {
            using ServiceProvider provider = CreateProvider(CreateConfiguration(new()
            {
                ["ServerOptions:Host"] = "localhost",
                ["ServerOptions:Port"] = "8080",
            }));

            ServerOptions options = provider.GetRequiredOption<ServerOptions>();

            options.Should().BeEquivalentTo(new ServerOptions { Host = "localhost", Port = 8080 });
        }

        [Fact]
        public void GetRequiredOption_ProviderExistingScalarSection_ReturnsValue()
        {
            using ServiceProvider provider = CreateProvider(CreateConfiguration(new()
            {
                ["Port"] = "8080",
            }));

            int port = provider.GetRequiredOption<int>("Port");

            port.Should().Be(8080);
        }

        [Fact]
        public void GetRequiredOption_MissingClassSectionWithExplicitName_ThrowsNamingThatSection()
        {
            IConfiguration configuration = CreateConfiguration(new());

            Action act = () => configuration.GetRequiredOption<ServerOptions>("Custom");

            act.Should().Throw<InvalidOperationException>()
                .WithMessage("Configuration section 'Custom' is missing or empty.");
        }

        [Fact]
        public void GetRequiredOption_MissingClassSectionWithoutName_ThrowsNamingTypeSection()
        {
            IConfiguration configuration = CreateConfiguration(new());

            Action act = () => configuration.GetRequiredOption<ServerOptions>();

            act.Should().Throw<InvalidOperationException>()
                .WithMessage("Configuration section 'ServerOptions' is missing or empty.");
        }

        [Fact]
        public void GetRequiredOption_ProviderMissingClassSectionWithExplicitName_ThrowsNamingThatSection()
        {
            using ServiceProvider provider = CreateProvider(CreateConfiguration(new()));

            Action act = () => provider.GetRequiredOption<ServerOptions>("Custom");

            act.Should().Throw<InvalidOperationException>()
                .WithMessage("Configuration section 'Custom' is missing or empty.");
        }

        [Fact]
        public void GetRequiredOption_ProviderMissingClassSectionWithoutName_ThrowsNamingTypeSection()
        {
            using ServiceProvider provider = CreateProvider(CreateConfiguration(new()));

            Action act = () => provider.GetRequiredOption<ServerOptions>();

            act.Should().Throw<InvalidOperationException>()
                .WithMessage("Configuration section 'ServerOptions' is missing or empty.");
        }

        [Fact]
        public void GetRequiredOption_MissingValueSectionWithExplicitName_ThrowsNamingThatSection()
        {
            IConfiguration configuration = CreateConfiguration(new());

            Action act = () => configuration.GetRequiredOption<int>("Port");

            act.Should().Throw<InvalidOperationException>()
                .WithMessage("Configuration section 'Port' is missing or empty.");
        }

        [Fact]
        public void GetRequiredOption_MissingValueSectionWithoutName_ThrowsNamingTypeSection()
        {
            IConfiguration configuration = CreateConfiguration(new());

            Action act = () => configuration.GetRequiredOption<TimeSpan>();

            act.Should().Throw<InvalidOperationException>()
                .WithMessage("Configuration section 'TimeSpan' is missing or empty.");
        }

        [Fact]
        public void GetRequiredOption_ProviderMissingValueSectionWithExplicitName_ThrowsNamingThatSection()
        {
            using ServiceProvider provider = CreateProvider(CreateConfiguration(new()));

            Action act = () => provider.GetRequiredOption<int>("Port");

            act.Should().Throw<InvalidOperationException>()
                .WithMessage("Configuration section 'Port' is missing or empty.");
        }

        [Fact]
        public void GetRequiredOption_ProviderMissingValueSectionWithoutName_ThrowsNamingTypeSection()
        {
            using ServiceProvider provider = CreateProvider(CreateConfiguration(new()));

            Action act = () => provider.GetRequiredOption<TimeSpan>();

            act.Should().Throw<InvalidOperationException>()
                .WithMessage("Configuration section 'TimeSpan' is missing or empty.");
        }

        [Fact]
        public void GetRequiredOption_SectionValueNotBindable_ThrowsNamingSectionAndType()
        {
            IConfiguration configuration = CreateConfiguration(new() { ["Custom"] = "garbage" });

            Action act = () => configuration.GetRequiredOption<ServerOptions>("Custom");

            act.Should().Throw<InvalidOperationException>()
                .WithMessage("Configuration section 'Custom' exists but cannot be bound to 'ServerOptions'.");
        }

        [Fact]
        public void GetRequiredOption_EmptySectionValue_ThrowsMissingOrEmpty()
        {
            IConfiguration configuration = CreateConfiguration(new() { ["Custom"] = "" });

            Action act = () => configuration.GetRequiredOption<ServerOptions>("Custom");

            act.Should().Throw<InvalidOperationException>()
                .WithMessage("Configuration section 'Custom' is missing or empty.");
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void GetOption_GenericOrArrayTypeWithoutSectionName_ThrowsAskingForOne(string? sectionName)
        {
            IConfiguration configuration = CreateConfiguration(new());
            using ServiceProvider provider = CreateProvider(configuration);

            Action[] generic =
            [
                () => configuration.GetOption<GenericOptions<int>>(sectionName),
                () => configuration.GetRequiredOption<GenericOptions<int>>(sectionName),
                () => provider.GetOption<GenericOptions<int>>(sectionName),
                () => provider.GetRequiredOption<GenericOptions<int>>(sectionName),
            ];
            Action[] array =
            [
                () => configuration.GetOption<ServerOptions[]>(sectionName),
                () => configuration.GetRequiredOption<ServerOptions[]>(sectionName),
                () => provider.GetOption<ServerOptions[]>(sectionName),
                () => provider.GetRequiredOption<ServerOptions[]>(sectionName),
            ];

            foreach (Action act in generic)
            {
                act.Should().Throw<ArgumentException>()
                    .WithMessage("An explicit sectionName is required for type 'GenericOptions`1'.*");
            }

            foreach (Action act in array)
            {
                act.Should().Throw<ArgumentException>()
                    .WithMessage("An explicit sectionName is required for type 'ServerOptions[]'.*");
            }
        }

        [Fact]
        public void GetOption_GenericTypeWithSectionName_BindsThatSection()
        {
            IConfiguration configuration = CreateConfiguration(new() { ["Custom:Value"] = "1" });
            GenericOptions<int> expected = new() { Value = 1 };

            configuration.GetOption<GenericOptions<int>>("Custom").Should().BeEquivalentTo(expected);
            configuration.GetRequiredOption<GenericOptions<int>>("Custom").Should().BeEquivalentTo(expected);
        }

        [Fact]
        public void GetOption_ArrayTypeWithSectionName_BindsThatSection()
        {
            IConfiguration configuration = CreateConfiguration(new() { ["Custom:0:Port"] = "8080" });
            ServerOptions[] expected = [new() { Port = 8080 }];

            configuration.GetOption<ServerOptions[]>("Custom").Should().BeEquivalentTo(expected);
            configuration.GetRequiredOption<ServerOptions[]>("Custom").Should().BeEquivalentTo(expected);
        }

        // AddSingletonOption<T>

        [Fact]
        public void AddSingletonOption_MissingSection_ResolvingThrowsInvalidOperationException()
        {
            IConfiguration configuration = CreateConfiguration(new());
            ServiceCollection services = new();
            services.AddSingleton<IConfiguration>(configuration);
            services.AddSingletonOption<ServerOptions>();
            using ServiceProvider provider = services.BuildServiceProvider();

            Action act = () => provider.GetRequiredService<ServerOptions>();

            act.Should().Throw<InvalidOperationException>();
        }

        [Fact]
        public void AddSingletonOption_ResolveOption_ReturnsBoundOption()
        {
            IConfiguration configuration = CreateConfiguration(new()
            {
                ["ServerOptions:Port"] = "8080",
            });
            ServiceCollection services = new();
            services.AddSingleton<IConfiguration>(configuration);
            services.AddSingletonOption<ServerOptions>();
            using ServiceProvider provider = services.BuildServiceProvider();

            ServerOptions options = provider.GetRequiredService<ServerOptions>();

            options.Should().BeEquivalentTo(new ServerOptions { Port = 8080 });
        }

        [Fact]
        public void AddSingletonOption_ResolvedTwice_ReturnsSameInstance()
        {
            IConfiguration configuration = CreateConfiguration(new()
            {
                ["ServerOptions:Port"] = "8080",
            });
            ServiceCollection services = new();
            services.AddSingleton<IConfiguration>(configuration);
            services.AddSingletonOption<ServerOptions>();
            using ServiceProvider provider = services.BuildServiceProvider();

            ServerOptions first = provider.GetRequiredService<ServerOptions>();
            ServerOptions second = provider.GetRequiredService<ServerOptions>();

            second.Should().BeSameAs(first);
        }

        // AddSingletonOption<TService, TImplementation>

        [Fact]
        public void AddSingletonOption_ResolveService_ReturnsBoundImplementation()
        {
            IConfiguration configuration = CreateConfiguration(new()
            {
                ["Greeter:Message"] = "hello",
            });
            ServiceCollection services = new();
            services.AddSingleton<IConfiguration>(configuration);
            services.AddSingletonOption<IGreeter, Greeter>();
            using ServiceProvider provider = services.BuildServiceProvider();

            IGreeter greeter = provider.GetRequiredService<IGreeter>();

            greeter.Should().BeOfType<Greeter>().Which.Message.Should().Be("hello");
        }
    }
}

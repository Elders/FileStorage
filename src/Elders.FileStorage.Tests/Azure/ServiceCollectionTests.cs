using System.Collections.Generic;
using FileStorage.Azure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FileStorage.Tests.Azure
{
    public class ServiceCollectionTests
    {
        static ServiceProvider Build(Dictionary<string, string> settings)
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(configuration);
            services.AddAzureStorage();
            return services.BuildServiceProvider();
        }

        [Fact]
        public void AddAzureStorage_binds_section_and_resolves_same_instance()
        {
            using (var provider = Build(new Dictionary<string, string>
            {
                ["AzureStorage:ConnectionString"] = "UseDevelopmentStorage=true",
                ["AzureStorage:Container"] = "files",
            }))
            {
                var concrete = provider.GetRequiredService<AzureFileStorageRepository>();

                Assert.Same(concrete, provider.GetRequiredService<IFileStorageRepository>());
                Assert.Equal("files", concrete.Container.Name);
            }
        }

        [Fact]
        public void AddAzureStorage_with_missing_container_fails_validation()
        {
            using (var provider = Build(new Dictionary<string, string>
            {
                ["AzureStorage:ConnectionString"] = "UseDevelopmentStorage=true",
            }))
            {
                Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IFileStorageRepository>());
            }
        }
    }
}

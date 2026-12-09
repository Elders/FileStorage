using System.Collections.Generic;
using FileStorage.FileSystem;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FileStorage.Tests.FileSystem
{
    public class FileSystemServiceCollectionTests
    {
        static ServiceProvider Build(Dictionary<string, string> settings)
        {
            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
            services.AddFileSystemStorage();
            return services.BuildServiceProvider();
        }

        [Fact]
        public void AddFileSystemStorage_binds_section_and_resolves_same_instance()
        {
            using (var provider = Build(new Dictionary<string, string> { ["FileSystemStorage:RootPath"] = "files" }))
            {
                var concrete = provider.GetRequiredService<FileSystemFileStorageRepository>();

                Assert.Same(concrete, provider.GetRequiredService<IFileStorageRepository>());
                Assert.EndsWith("files" + System.IO.Path.DirectorySeparatorChar, concrete.RootPath);
            }
        }

        [Fact]
        public void AddFileSystemStorage_with_missing_root_fails_validation()
        {
            using (var provider = Build(new Dictionary<string, string>()))
                Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IFileStorageRepository>());
        }
    }
}

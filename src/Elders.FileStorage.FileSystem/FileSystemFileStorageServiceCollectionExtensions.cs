using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace FileStorage.FileSystem
{
    public static class FileSystemFileStorageServiceCollectionExtensions
    {
        public static IServiceCollection AddFileSystemStorage(this IServiceCollection services, string configSectionPath = "FileSystemStorage")
        {
            services.AddFileStorage();
            services.AddOptions<FileSystemStorageOptions>().BindConfiguration(configSectionPath);
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<FileSystemStorageOptions>, FileSystemStorageOptionsValidator>());
            services.TryAddSingleton(provider => new FileSystemFileStorageRepository(
                provider.GetRequiredService<IOptions<FileSystemStorageOptions>>().Value,
                provider.GetRequiredService<IFileGenerator>()));
            services.TryAddSingleton<IFileStorageRepository>(provider => provider.GetRequiredService<FileSystemFileStorageRepository>());

            return services;
        }

        sealed class FileSystemStorageOptionsValidator : IValidateOptions<FileSystemStorageOptions>
        {
            public ValidateOptionsResult Validate(string name, FileSystemStorageOptions options)
            {
                try
                {
                    options.Validate();
                    return ValidateOptionsResult.Success;
                }
                catch (ArgumentException ex)
                {
                    return ValidateOptionsResult.Fail(ex.Message);
                }
            }
        }
    }
}

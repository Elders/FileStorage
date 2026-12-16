using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace FileStorage.AmazonS3
{
    public static class AmazonS3FileStorageServiceCollectionExtensions
    {
        public static IServiceCollection AddAmazonS3Storage(this IServiceCollection services, string configSectionPath = "AmazonS3Storage")
        {
            services.AddFileStorage();
            services.AddOptions<AmazonS3StorageOptions>().BindConfiguration(configSectionPath);
            services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<AmazonS3StorageOptions>, AmazonS3StorageOptionsValidator>());
            services.TryAddSingleton(provider => new AmazonS3FileStorageRepository(
                provider.GetRequiredService<IOptions<AmazonS3StorageOptions>>().Value,
                provider.GetRequiredService<IFileGenerator>()));
            services.TryAddSingleton<IFileStorageRepository>(provider => provider.GetRequiredService<AmazonS3FileStorageRepository>());

            return services;
        }

        sealed class AmazonS3StorageOptionsValidator : IValidateOptions<AmazonS3StorageOptions>
        {
            public ValidateOptionsResult Validate(string name, AmazonS3StorageOptions options)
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

using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Amazon.S3.Transfer;
using Amazon.S3.Util;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Storage.AWS3.Extensions;
using Storage.AWS3.Models;
using System.Net;

namespace Storage.AWS3.Services
{
    public class StorageService : IStorageService
    {
        /// <summary>
        /// Part size for a multipart upload, and therefore also the size above which
        /// <see cref="TransferUtility"/> switches from one PutObject to concurrent parts.
        /// </summary>
        private const long PartSizeBytes = 8L * 1024 * 1024;             // 8 MB

        private readonly AWS3Options _storageConfig;
        private readonly string _bucketName;
        private readonly IConfiguration _configuration;
        public StorageService(IConfiguration configuration)
        {
            _storageConfig = configuration.GetAWSConfigurationOptions();
            _bucketName = _storageConfig.DefaultBucket;
            _configuration = configuration;
        }

        public async Task<StoredFile> Upload(IFormFile? file, CancellationToken cancellationToken = default)
        {
            if (file is null)
                return new StoredFile();

            try
            {
                // Load AWS config
                var options = AWS3OptionsExtension.GetAWSConfigurationOptions(_configuration);
                var region = RegionEndpoint.EUNorth1;
                var credential = AWS3ConfigurationExtension.GetBasicAWSCredentials(_configuration);

                // Validate credentials
                if (credential == null)
                    throw new ArgumentException("AWS credentials not found.");

                var key = Guid.NewGuid();
                var stream = file.OpenReadStream();
                var bucketName = options.DefaultBucket;
                var fileNameStorage = GetFileName(key, file.FileName);

                var client = CreateS3Client(credential, region);
                await EnsureBucketExistsAsync(client, bucketName, region, cancellationToken);

                await UploadStreamAsync(
                    client, bucketName, fileNameStorage, stream,
                    GetContentType(file.FileName), cancellationToken);

                return new StoredFile
                {
                    FileName = file.FileName,
                    Key = fileNameStorage,
                    Extension = Path.GetExtension(file.FileName),
                    FileSize = file.Length,
                    Url = GetUploadedFileUrl(fileNameStorage)

                };
            }
            catch (Exception ex)
            {
                // Typed so the API answers 503 "upload failed, try again" instead of a bare 500,
                // and so the log row names the file and its size.
                throw new StorageUploadException(file.FileName, file.Length, ex);
            }
        }

        public async Task<string> UploadLocalVideoToS3Async(string localFilePath, CancellationToken cancellationToken = default)
        {
            if (!File.Exists(localFilePath))
                throw new FileNotFoundException("File not found", localFilePath);
            // Load AWS config
            var options = AWS3OptionsExtension.GetAWSConfigurationOptions(_configuration);
            var region = RegionEndpoint.EUNorth1;
            var credential = AWS3ConfigurationExtension.GetBasicAWSCredentials(_configuration);

            // Validate credentials
            if (credential == null)
                throw new ArgumentException("AWS credentials not found.");

            var client = CreateS3Client(credential, region);

            var fileTransferUtility = new TransferUtility(client);
            var key = Guid.NewGuid();
            var bucketName = options.DefaultBucket;
            var safeTimestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

            var fileNameStorage = GetFileName(key, $"MergeVideo_{safeTimestamp}.mp4");
            var uploadRequest = new TransferUtilityUploadRequest
            {
                BucketName = bucketName,
                FilePath = localFilePath,
                Key = fileNameStorage,
                ContentType = "video/mp4", // Adjust if needed
            };

            await fileTransferUtility.UploadAsync(uploadRequest);

           return GetUploadedFileUrl(fileNameStorage);
        }
        public async Task<StoredFile> UploadWithKeyPrefix(IFormFile file, string keyPrefix, CancellationToken cancellationToken = default)
        {
            var options = AWS3OptionsExtension.GetAWSConfigurationOptions(_configuration);
            var region = RegionEndpoint.EUNorth1;
            var credential = AWS3ConfigurationExtension.GetBasicAWSCredentials(_configuration);

            if (credential == null)
                throw new ArgumentException("AWS credentials not found.");

            var ext = Path.GetExtension(file.FileName);
            var key = $"{keyPrefix.TrimEnd('/')}/{Guid.NewGuid():N}{ext}";
            var bucketName = options.DefaultBucket;

            using var stream = file.OpenReadStream();
            var client = CreateS3Client(credential, region);
            await EnsureBucketExistsAsync(client, bucketName, region, cancellationToken);

            try
            {
                await UploadStreamAsync(
                    client, bucketName, key, stream, GetContentType(file.FileName), cancellationToken);
            }
            catch (Exception ex)
            {
                throw new StorageUploadException(file.FileName, file.Length, ex);
            }

            return new StoredFile
            {
                FileName = file.FileName,
                Key = key,
                Extension = ext,
                FileSize = file.Length,
                Url = GetUploadedFileUrl(key)
            };
        }

        public async Task<List<StoredFile>?> UploadFiles(List<IFormFile>? files, CancellationToken cancellationToken = default)
        {
            if (files == null || files.Count == 0)
            {
                return new List<StoredFile>();
            }

            var uploadedFiles = new List<StoredFile>();

            foreach (var file in files)
            {
                var result = await Upload(file, cancellationToken);
                uploadedFiles.Add(result);
            }

            return uploadedFiles;
        }
        public async Task<bool> Delete(string key, CancellationToken cancellationToken = default)
        {
            var options = AWS3OptionsExtension.GetAWSConfigurationOptions(_configuration);
            var region = RegionEndpoint.EUNorth1;
            var credential = AWS3ConfigurationExtension.GetBasicAWSCredentials(_configuration);
            var bucketName = options.DefaultBucket;

            var client = CreateS3Client(credential, region);
            await EnsureBucketExistsAsync(client, bucketName, region, cancellationToken);

            var deleteRequest = new DeleteObjectRequest
            {
                BucketName = bucketName,
                Key = key
            };

            try
            {
                var response = await client.DeleteObjectAsync(deleteRequest, cancellationToken);
                // Check the response for success
                return response.HttpStatusCode == HttpStatusCode.NoContent;
            }
            catch (AmazonS3Exception ex)
            {
                // Handle exceptions, such as object not found
                // Log the error or perform other error handling as needed
                return false;
            }
        }
        public async Task<string?> DownloadFileUrl(string? key, CancellationToken cancellationToken)
        {
            try
            {
                if (string.IsNullOrEmpty(key)) return null;
                var options = AWS3OptionsExtension.GetAWSConfigurationOptions(_configuration);
                var region = RegionEndpoint.EUNorth1;
                var credential = AWS3ConfigurationExtension.GetBasicAWSCredentials(_configuration);
                var bucketName = options.DefaultBucket;

                var client = CreateS3Client(credential, region);
                await EnsureBucketExistsAsync(client, bucketName, region, cancellationToken);

                // Generate a pre-signed URL for the object with a specific key
                var request = new GetPreSignedUrlRequest
                {
                    BucketName = bucketName,
                    Key = key,
                    Expires = DateTime.Now.AddHours(1) // Adjust expiration as needed

                };

                var url = client.GetPreSignedURL(request);
                return url;
            }
            catch (AmazonS3Exception e)
            {
                throw;

            }
            catch (Exception)
            {

                throw;
            }

        }
        public async Task<DownloadedFile> DownloadFile(string key, CancellationToken cancellationToken)
        {
            var options = AWS3OptionsExtension.GetAWSConfigurationOptions(_configuration);
            var bucketName = options.DefaultBucket;
            var region = RegionEndpoint.EUNorth1;
            var credential = AWS3ConfigurationExtension.GetBasicAWSCredentials(_configuration);
            using (var s3Client = CreateS3Client(credential, region))
            {
                using (var transferUtility = new TransferUtility(s3Client))
                {
                    var downloadRequest = new TransferUtilityDownloadRequest
                    {
                        BucketName = bucketName,
                        Key = key,
                        FilePath = "D:\\images\\" + key
                    };


                    // Download the file asynchronously
                    await transferUtility.DownloadAsync(downloadRequest, cancellationToken);

                    // Determine the content type based on the file extension
                    string contentType = GetContentType(key);

                    // Read the file from the local file path
                    var fileBytes = File.ReadAllBytes(downloadRequest.FilePath);

                    // Return the file as a FileContentResult
                    return new DownloadedFile(fileBytes, contentType, key);

                }
            }
        }
        public async Task<string> DownloadVideoFromS3ToLocalAsync(string keyOrUrl, string localFileName, CancellationToken cancellationToken)
        {
            var videoDirectory = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "videos");
            if (!Directory.Exists(videoDirectory))
                Directory.CreateDirectory(videoDirectory);

            var localPath = Path.Combine(videoDirectory, localFileName);

            // If it's a full URL, download directly
            if (keyOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                using var httpClient = new HttpClient();
                using var response = await httpClient.GetAsync(keyOrUrl);
                response.EnsureSuccessStatusCode();

                await using var stream = await response.Content.ReadAsStreamAsync();
                await using var fileStream = new FileStream(localPath, FileMode.Create, FileAccess.Write);
                await stream.CopyToAsync(fileStream);

                return localPath;
            }

            // Otherwise assume it's a key — get presigned URL and download it
            var url = await DownloadFileUrl(keyOrUrl, cancellationToken);
            if (string.IsNullOrWhiteSpace(url))
                throw new Exception("Failed to get presigned S3 URL.");

            using (var client = new HttpClient())
            {
                using var response = await client.GetAsync(url);
                response.EnsureSuccessStatusCode();

                await using var stream = await response.Content.ReadAsStreamAsync();
                await using var fileStream = new FileStream(localPath, FileMode.Create, FileAccess.Write);
                await stream.CopyToAsync(fileStream);
            }

            return localPath;
        }

        public string? GetPreSignedUrl(string? key, TimeSpan? expiresIn = null)
        {
            if (string.IsNullOrEmpty(key)) return null;

            try
            {
                var region = RegionEndpoint.EUNorth1;
                var credential = AWS3ConfigurationExtension.GetBasicAWSCredentials(_configuration);
                if (credential == null) return null;

                using var client = CreateS3Client(credential, region);
                var request = new GetPreSignedUrlRequest
                {
                    BucketName = _bucketName,
                    Key = key,
                    Verb = HttpVerb.GET,
                    Expires = DateTime.UtcNow.Add(expiresIn ?? TimeSpan.FromHours(1))
                };

                return client.GetPreSignedURL(request);
            }
            catch (Exception ex)
            {
                // Never surface a raw AWS error to the caller; log and degrade gracefully.
                Console.WriteLine($"Pre-signed URL generation failed for key '{key}': {ex.Message}");
                return null;
            }
        }

        public string GetUploadedFileUrl(string key)
        {
            var region = _storageConfig.Region;
            var bucketName = _bucketName;

            // If the bucket is public, construct the direct URL
            return $"https://{bucketName}.s3.{region}.amazonaws.com/{key}";
        }
        #region Helpers

        // Centralizes AmazonS3Client creation so every call site gets a generous timeout — the AWS
        // SDK's default HTTP timeout (~100s) was aborting PutObject/GetObject calls for large
        // (100MB+) files before the transfer to S3 even finished.
        //
        // Timeout covers the whole request; ReadWriteTimeout covers a single stalled read/write on
        // the socket. Both are needed: a large upload over a slow line is not stalled, it is just
        // slow, and only the pair of them tells those two cases apart. MaxErrorRetry lets a part
        // that fails on a flaky connection be retried instead of failing the whole file.
        private static AmazonS3Client CreateS3Client(BasicAWSCredentials credential, RegionEndpoint region)
        {
            var config = new AmazonS3Config
            {
                RegionEndpoint = region,
                Timeout = TimeSpan.FromMinutes(30),
                ReadWriteTimeout = TimeSpan.FromMinutes(30),
                MaxErrorRetry = 3
            };
            return new AmazonS3Client(credential, config);
        }

        /// <summary>
        /// Sends one stream to S3.
        ///
        /// Uses <see cref="TransferUtility"/> rather than a single <c>PutObject</c>: above
        /// <see cref="PartSizeBytes"/> it splits the file into parts, so a part that fails on a
        /// flaky line is retried on its own instead of losing the whole file, and the stream is
        /// never held in memory in one piece.
        ///
        /// Parts are sent ONE AT A TIME (<c>ConcurrentServiceRequests = 1</c>), not in parallel.
        /// Measured on a 40 MB drawing: the SDK default of 10 concurrent parts took 539s against
        /// 272s sequentially, because an upload from a site connection is limited by the uplink
        /// itself — parallel parts only compete for the same bandwidth and add latency. Raise this
        /// only if a measurement on the actual server says the uplink has headroom.
        /// </summary>
        private static async Task UploadStreamAsync(
            IAmazonS3 client,
            string bucketName,
            string key,
            Stream stream,
            string contentType,
            CancellationToken cancellationToken)
        {
            using var transfer = new TransferUtility(client, new TransferUtilityConfig
            {
                ConcurrentServiceRequests = 1
            });

            var request = new TransferUtilityUploadRequest
            {
                BucketName = bucketName,
                Key = key,
                InputStream = stream,
                ContentType = contentType,
                PartSize = PartSizeBytes,
                AutoCloseStream = false
            };

            request.Metadata.Add("Content-Type", contentType);

            await transfer.UploadAsync(request, cancellationToken);
        }

        private static string GetFileName(Guid blobId, string contentType)
        {
            var fileSplit = contentType.Split('.');
            var fileExtension = fileSplit[^1];
            var blobFileName = blobId.ToString();
            if (fileSplit.Length > 1) blobFileName += "." + fileExtension;
            return blobFileName;
        }

        private static string GetContentType(string? filePath)
        {

            // Determine content type based on file extension
            string extension = Path.GetExtension(filePath).ToLower();

            switch (extension)
            {
                case ".jpg":
                case ".jpeg":
                    return "image/jpeg";
                case ".png":
                    return "image/png";
                case ".pdf":
                    return "application/pdf";
                // Add more cases for other file types as needed
                default:
                    return "application/octet-stream"; // Default content type for unknown types
            }
        }
        private async Task EnsureBucketExistsAsync(IAmazonS3 client, string bucketName, RegionEndpoint region, CancellationToken cancellationToken = default)
        {
            var exists = await AmazonS3Util.DoesS3BucketExistV2Async(client, bucketName);
            if (!exists)
            {
                Console.WriteLine($"Bucket '{bucketName}' does not exist. Creating...");

                var createRequest = new PutBucketRequest
                {
                    BucketName = bucketName,
                    UseClientRegion = true
                };

                var response = await client.PutBucketAsync(createRequest, cancellationToken);

                if (response.HttpStatusCode != HttpStatusCode.OK)
                {
                    throw new AmazonS3Exception($"Failed to create bucket '{bucketName}'. Status: {response.HttpStatusCode}");
                }
            }
        }
        #endregion
    }
}

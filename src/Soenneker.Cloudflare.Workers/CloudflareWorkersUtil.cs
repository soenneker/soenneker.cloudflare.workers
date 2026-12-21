using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Kiota.Abstractions;
using Microsoft.Kiota.Abstractions.Serialization;
using Soenneker.Cloudflare.OpenApiClient.Accounts.Item.Workers.Domains;
using Soenneker.Cloudflare.OpenApiClient.Accounts.Item.Workers.Domains.Item;
using Soenneker.Cloudflare.OpenApiClient.Accounts.Item.Workers.Scripts;
using Soenneker.Cloudflare.OpenApiClient.Accounts.Item.Workers.Scripts.Item;
using Soenneker.Cloudflare.OpenApiClient.Models;
using Soenneker.Cloudflare.Utils.Client.Abstract;
using Soenneker.Cloudflare.Workers.Abstract;
using Soenneker.Extensions.Task;
using Soenneker.Extensions.ValueTask;
using Soenneker.Utils.File.Abstract;

namespace Soenneker.Cloudflare.Workers;

/// <inheritdoc cref="ICloudflareWorkersUtil" />
public sealed class CloudflareWorkersUtil : ICloudflareWorkersUtil
{
    private static readonly Dictionary<string, ParsableFactory<IParsable>> _errorMapping = new()
    {
        ["4XX"] = WorkersApiResponseCommonFailure.CreateFromDiscriminatorValue
    };

    private static readonly Action<ILogger, string?, string?, Exception?> _logCreate =
        LoggerMessage.Define<string?, string?>(LogLevel.Information, default, "Creating or updating Worker {Name} in account {AccountId}");

    private static readonly Action<ILogger, string?, Exception?> _logCreateSucceeded =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Successfully created or updated Worker {Name}");

    private static readonly Action<ILogger, string?, Exception?> _logCreateFailed =
        LoggerMessage.Define<string?>(LogLevel.Error, default, "Failed to create or update Worker {Name}");

    private static readonly Action<ILogger, string?, string?, Exception?> _logGet =
        LoggerMessage.Define<string?, string?>(LogLevel.Information, default, "Getting Worker {Name} from account {AccountId}");

    private static readonly Action<ILogger, string?, Exception?> _logGetSucceeded =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Successfully retrieved Worker {Name}");

    private static readonly Action<ILogger, string?, Exception?> _logGetFailed =
        LoggerMessage.Define<string?>(LogLevel.Error, default, "Failed to get Worker {Name}");

    private static readonly Action<ILogger, string?, string?, Exception?> _logDelete =
        LoggerMessage.Define<string?, string?>(LogLevel.Information, default, "Deleting Worker {Name} from account {AccountId}");

    private static readonly Action<ILogger, string?, Exception?> _logDeleteSucceeded =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Successfully deleted Worker {Name}");

    private static readonly Action<ILogger, string?, Exception?> _logDeleteFailed =
        LoggerMessage.Define<string?>(LogLevel.Error, default, "Failed to delete Worker {Name}");

    private static readonly Action<ILogger, string?, Exception?> _logList =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Listing Workers in account {AccountId}");

    private static readonly Action<ILogger, string?, string?, Exception?> _logUploadFromFile =
        LoggerMessage.Define<string?, string?>(LogLevel.Information, default, "Uploading Worker {Name} from file {FilePath}");

    private static readonly Action<ILogger, string?, string?, Exception?> _logUploadFromFileFailed =
        LoggerMessage.Define<string?, string?>(LogLevel.Error, default, "Failed to upload Worker {Name} from file {FilePath}");

    private static readonly Action<ILogger, string?, string?, Exception?> _logAddCustomDomain =
        LoggerMessage.Define<string?, string?>(LogLevel.Information, default, "Adding custom domain {DomainName} to Worker {WorkerName}");

    private static readonly Action<ILogger, string?, string?, Exception?> _logAddCustomDomainSucceeded =
        LoggerMessage.Define<string?, string?>(LogLevel.Information, default, "Successfully added custom domain {DomainName} to Worker {WorkerName}");

    private static readonly Action<ILogger, string?, string?, Exception?> _logAddCustomDomainFailed =
        LoggerMessage.Define<string?, string?>(LogLevel.Error, default, "Failed to add custom domain {DomainName} to Worker {WorkerName}");

    private static readonly Action<ILogger, string?, Exception?> _logRemoveCustomDomain =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Removing custom domain {DomainId} from Worker");

    private static readonly Action<ILogger, string?, Exception?> _logRemoveCustomDomainSucceeded =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Successfully removed custom domain {DomainId} from Worker");

    private static readonly Action<ILogger, string?, Exception?> _logRemoveCustomDomainFailed =
        LoggerMessage.Define<string?>(LogLevel.Error, default, "Failed to remove custom domain {DomainId} from Worker");

    private static readonly Action<ILogger, string?, Exception?> _logListCustomDomains =
        LoggerMessage.Define<string?>(LogLevel.Information, default, "Listing custom domains for Workers in account {AccountId}");

    private readonly ILogger<CloudflareWorkersUtil> _logger;
    private readonly ICloudflareClientUtil _clientUtil;
    private readonly IFileUtil _fileUtil;

    public CloudflareWorkersUtil(ICloudflareClientUtil clientUtil, ILogger<CloudflareWorkersUtil> logger, IFileUtil fileUtil)
    {
        _clientUtil = clientUtil;
        _logger = logger;
        _fileUtil = fileUtil;
    }

    public async ValueTask<WorkersScriptResponseSingle?> Create(string accountId, string name, string scriptContent,
        CancellationToken cancellationToken = default)
    {
        _logCreate(_logger, name, accountId, null);
        IRequestAdapter adapter = await _clientUtil.GetRequestAdapter(cancellationToken).NoSync();
        try
        {
            var multipartBody = new MultipartBody();
            multipartBody.AddOrReplacePart("script", "text/plain", scriptContent);
            WorkersScriptResponseSingle? result =
                await BuildScript(adapter, accountId, name).Content.PutAsync(multipartBody, null, cancellationToken).NoSync();
            _logCreateSucceeded(_logger, name, null);
            return result;
        }
        catch (Exception ex)
        {
            _logCreateFailed(_logger, name, ex);
            throw;
        }
    }

    public async ValueTask<string?> Get(string accountId, string name,
        CancellationToken cancellationToken = default)
    {
        _logGet(_logger, name, accountId, null);
        IRequestAdapter adapter = await _clientUtil.GetRequestAdapter(cancellationToken).NoSync();
        try
        {
            RequestInformation request = BuildScript(adapter, accountId, name).ToGetRequestInformation();
            // Preserve the raw script response instead of parsing it as the generated form-data model.
            string? result = await adapter.SendPrimitiveAsync<string>(request, _errorMapping, cancellationToken).NoSync();
            _logGetSucceeded(_logger, name, null);
            return result;
        }
        catch (Exception ex)
        {
            _logGetFailed(_logger, name, ex);
            throw;
        }
    }

    public ValueTask<WorkersScriptResponseSingle?> Update(string accountId, string name, string scriptContent,
        CancellationToken cancellationToken = default) => Create(accountId, name, scriptContent, cancellationToken);

    public async ValueTask Delete(string accountId, string name, CancellationToken cancellationToken = default)
    {
        _logDelete(_logger, name, accountId, null);
        IRequestAdapter adapter = await _clientUtil.GetRequestAdapter(cancellationToken).NoSync();
        try
        {
            await BuildScript(adapter, accountId, name).DeleteAsync(cancellationToken: cancellationToken).NoSync();
            _logDeleteSucceeded(_logger, name, null);
        }
        catch (Exception ex)
        {
            _logDeleteFailed(_logger, name, ex);
            throw;
        }
    }

    public async ValueTask<IEnumerable<WorkersScriptResponseCollectionAllOf2ResultItem>> List(string accountId, CancellationToken cancellationToken = default)
    {
        _logList(_logger, accountId, null);
        IRequestAdapter adapter = await _clientUtil.GetRequestAdapter(cancellationToken).NoSync();
        try
        {
            WorkersScriptResponseCollection? result = await BuildScripts(adapter, accountId).GetAsync(cancellationToken: cancellationToken).NoSync();
            _logger.LogInformation("Successfully listed Workers");
            return result?.Result is { } items ? items : Array.Empty<WorkersScriptResponseCollectionAllOf2ResultItem>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list Workers");
            throw;
        }
    }

    public async ValueTask<WorkersScriptResponseSingle?> UploadFromFile(string accountId, string name, string filePath,
        CancellationToken cancellationToken = default)
    {
        _logUploadFromFile(_logger, name, filePath, null);

        try
        {
            string scriptContent = await _fileUtil.Read(filePath, log: false, cancellationToken).NoSync();
            return await Create(accountId, name, scriptContent, cancellationToken).NoSync();
        }
        catch (Exception ex)
        {
            _logUploadFromFileFailed(_logger, name, filePath, ex);
            throw;
        }
    }

    public async ValueTask<WorkersDomainsUpdate200Response?> AddCustomDomain(string accountId, string workerName, string domainName, string zoneId,
        CancellationToken cancellationToken = default)
    {
        _logAddCustomDomain(_logger, domainName, workerName, null);
        IRequestAdapter adapter = await _clientUtil.GetRequestAdapter(cancellationToken).NoSync();
        try
        {
            var domain = new WorkersDomainsUpdateRequest
            {
                Hostname = domainName,
                ZoneId = zoneId,
                Service = workerName
            };

            WorkersDomainsUpdate200Response? result = await BuildDomains(adapter, accountId).PutAsync(domain, cancellationToken: cancellationToken).NoSync();
            _logAddCustomDomainSucceeded(_logger, domainName, workerName, null);
            return result;
        }
        catch (Exception ex)
        {
            _logAddCustomDomainFailed(_logger, domainName, workerName, ex);
            throw;
        }
    }

    public async ValueTask RemoveCustomDomain(string accountId, string domainId, CancellationToken cancellationToken = default)
    {
        _logRemoveCustomDomain(_logger, domainId, null);
        IRequestAdapter adapter = await _clientUtil.GetRequestAdapter(cancellationToken).NoSync();
        try
        {
            await BuildDomain(adapter, accountId, domainId).DeleteAsync(cancellationToken: cancellationToken).NoSync();
            _logRemoveCustomDomainSucceeded(_logger, domainId, null);
        }
        catch (Exception ex)
        {
            _logRemoveCustomDomainFailed(_logger, domainId, ex);
            throw;
        }
    }

    public async ValueTask<IEnumerable<WorkersDomain>> ListCustomDomains(string accountId, CancellationToken cancellationToken = default)
    {
        _logListCustomDomains(_logger, accountId, null);
        IRequestAdapter adapter = await _clientUtil.GetRequestAdapter(cancellationToken).NoSync();
        try
        {
            WorkersDomainsList200Response? result = await BuildDomains(adapter, accountId).GetAsync(cancellationToken: cancellationToken).NoSync();
            _logger.LogInformation("Successfully listed custom domains for Workers");
            return result?.Result is { } items ? items : Array.Empty<WorkersDomain>();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list custom domains for Workers");
            throw;
        }
    }

    internal static ScriptsRequestBuilder BuildScripts(IRequestAdapter adapter, string accountId)
    {
        string baseUrl = adapter.BaseUrl ?? throw new InvalidOperationException("The Cloudflare request adapter has no base URL.");
        return new ScriptsRequestBuilder(new Dictionary<string, object> { ["baseurl"] = baseUrl, ["accountId"] = accountId }, adapter);
    }

    internal static WithScriptNameItemRequestBuilder BuildScript(IRequestAdapter adapter, string accountId, string scriptName)
    {
        string baseUrl = adapter.BaseUrl ?? throw new InvalidOperationException("The Cloudflare request adapter has no base URL.");
        return new WithScriptNameItemRequestBuilder(new Dictionary<string, object> { ["baseurl"] = baseUrl, ["accountId"] = accountId, ["scriptName"] = scriptName }, adapter);
    }

    internal static DomainsRequestBuilder BuildDomains(IRequestAdapter adapter, string accountId)
    {
        string baseUrl = adapter.BaseUrl ?? throw new InvalidOperationException("The Cloudflare request adapter has no base URL.");
        return new DomainsRequestBuilder(new Dictionary<string, object> { ["baseurl"] = baseUrl, ["accountId"] = accountId }, adapter);
    }

    internal static WithDomainItemRequestBuilder BuildDomain(IRequestAdapter adapter, string accountId, string domainId)
    {
        string baseUrl = adapter.BaseUrl ?? throw new InvalidOperationException("The Cloudflare request adapter has no base URL.");
        return new WithDomainItemRequestBuilder(new Dictionary<string, object> { ["baseurl"] = baseUrl, ["accountId"] = accountId, ["domainId"] = domainId }, adapter);
    }
}

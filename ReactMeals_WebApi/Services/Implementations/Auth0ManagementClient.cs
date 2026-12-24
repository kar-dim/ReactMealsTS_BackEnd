using ReactMeals_WebApi.Common;
using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Services.Interfaces;
using RestSharp;
using System.Net;

namespace ReactMeals_WebApi.Services.Implementations;

public class Auth0ManagementClient(RestClient client, IJwtRenewalService jwtRenewalService, ILogger<Auth0ManagementClient> logger) : IAuth0ManagementClient
{
    // Auth0 gives us up to 100 users per page, and 1000 in total
    private const int PageSize = 100;
    private const int MaxPages = 10;
    private const string UserFields = "user_id,email,user_metadata";

    public async Task<Result<List<UserDTO>>> GetUsersAsync(CancellationToken cancellationToken)
    {
        List<UserDTO> users = [];
        for (var page = 0; page < MaxPages; page++)
        {
            var request = new RestRequest("api/v2/users")
                .AddQueryParameter("page", page)
                .AddQueryParameter("per_page", PageSize)
                .AddQueryParameter("sort", "created_at:1")
                .AddQueryParameter("fields", UserFields);
            var response = await SendAsync<List<Auth0User>>(request, cancellationToken);
            if (!response.IsSuccessful || response.Data == null)
                return Result<List<UserDTO>>.Failure(ErrorKind.Upstream, ErrorMessages.InternalError);

            users.AddRange(response.Data.Where(user => !string.IsNullOrWhiteSpace(user?.UserId)).Select(user => user.ToUserDTO()));
            if (response.Data.Count < PageSize)
                return Result<List<UserDTO>>.Success(users);
        }
        logger.LogWarning("Auth0 returns up to {Max} users, there may be more", MaxPages * PageSize);
        return Result<List<UserDTO>>.Success(users);
    }

    public async Task<Result> UpdateUserAsync(UserDTO user)
    {
        var current = await SendAsync<Auth0User>(UserRequest(user.UserId, Method.Get).AddQueryParameter("fields", UserFields));
        if (current.StatusCode == HttpStatusCode.NotFound)
            return Result.Failure(ErrorKind.NotFound, ErrorMessages.UserNotFound);
        if (!current.IsSuccessful || current.Data == null)
            return Result.Failure(ErrorKind.Upstream, ErrorMessages.InternalError);

        var newEmail = string.Equals(current.Data.Email, user.Email, StringComparison.OrdinalIgnoreCase) ? null : user.Email;
        var patch = new Auth0UserPatch(newEmail, new Auth0UserMetadataPatch(user.Name, user.LastName, user.Address));
        var response = await SendAsync<Auth0User>(UserRequest(user.UserId, Method.Patch).AddJsonBody(patch));
        return response.StatusCode switch
        {
            HttpStatusCode.OK => Result.Success(),
            HttpStatusCode.NotFound => Result.Failure(ErrorKind.NotFound, ErrorMessages.UserNotFound),
            HttpStatusCode.BadRequest or HttpStatusCode.Conflict => Result.Failure(ErrorKind.Validation, ErrorMessages.UserRejectedByAuth0),
            _ => Result.Failure(ErrorKind.Upstream, ErrorMessages.InternalError)
        };
    }

    // Auth0 says OK even if the user is already gone
    public async Task<Result> DeleteUserAsync(string userId)
    {
        var response = await SendAsync<object>(UserRequest(userId, Method.Delete));
        return response.StatusCode == HttpStatusCode.NoContent
            ? Result.Success()
            : Result.Failure(ErrorKind.Upstream, ErrorMessages.InternalError);
    }

    private static RestRequest UserRequest(string userId, Method method) =>
        new RestRequest("api/v2/users/{id}", method).AddUrlSegment("id", userId);

    private async Task<RestResponse<T>> SendAsync<T>(RestRequest request, CancellationToken cancellationToken = default)
    {
        request.AddHeader("Authorization", $"Bearer {jwtRenewalService.ManagementApiToken}");
        var response = await client.ExecuteAsync<T>(request, cancellationToken);
        if (!response.IsSuccessful)
            logger.LogError(response.ErrorException, "Auth0 {Method} {Resource} failed with status {Status}", request.Method, request.Resource, response.StatusCode);
        return response;
    }
}

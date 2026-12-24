using Microsoft.EntityFrameworkCore;
using ReactMeals_WebApi.Contexts;
using ReactMeals_WebApi.DTO;
using ReactMeals_WebApi.Models;

namespace ReactMeals_WebApi.Repositories;

// Our users live in Auth0. We keep a copy here, but it can be missing if the sign up call failed.
// That's why every save here also adds the user if needed.
public class UserRepository(MainDbContext context)
{
    public Task<DateTime?> GetDeletedAtAsync(string userId) =>
        context.Users.Where(user => user.User_Id == userId).Select(user => user.DeletedAt).FirstOrDefaultAsync();

    public Task SaveDetailsAsync(UserDTO details) => UpsertAsync(details.UserId, user => user.SetDetails(details));

    public Task EnsureExistsAsync(string userId) => UpsertAsync(userId, user => user.DeletedAt = null);

    public Task AnonymizeAsync(string userId) => UpsertAsync(userId, user => user.Anonymize());

    private async Task UpsertAsync(string userId, Action<User> change)
    {
        for (var firstAttempt = true; ; firstAttempt = false)
        {
            var user = await context.Users.FindAsync(userId);
            var isNew = user == null;
            if (isNew)
            {
                user = new User { User_Id = userId };
                context.Users.Add(user);
            }
            change(user);
            try
            {
                await context.SaveChangesAsync();
                return;
            }
            catch (DbUpdateException) when (isNew && firstAttempt)
            {
                // Another request may have just added this user. Read it again and try once more
                context.Entry(user).State = EntityState.Detached;
            }
        }
    }
}

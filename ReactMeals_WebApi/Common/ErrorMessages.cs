namespace ReactMeals_WebApi.Common;

public static class ErrorMessages
{
    public const string InternalError = "Internal server error. Please try again later.";
    public const string UserNotFound = "User not found";
    public const string BadUserRequest = "User ID, email, name, last name and address are all required";
    public const string UserDetailsTooLong = "User details are too long";
    public const string CannotDeleteYourself = "You can't delete your own account";
    public const string UserRejectedByAuth0 = "Auth0 rejected these user details";

    public const string DishNotFound = "Dish not found";
    public const string DishNameTaken = "A dish with that name already exists";
    public const string DishHasOrders = "Dish belongs to an existing order";
    public const string BadDishPriceRequest = "Dish price is not valid";
    public const string BadDishNameRequest = "Dish name is not valid";
    public const string DishTextTooLong = "Dish description or extended info is too long";
    public const string BadDishImageRequest = "Dish image is not valid";

    public const string BadOrderRequest = "Invalid order data";
    public const string OrderDishUnavailable = "A dish in this order is no longer available";
    public const string OrderKeyReused = "This order key was already used for a different order";
}

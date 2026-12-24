namespace ReactMeals_WebApi.Auth;

public static class PolicyNames
{
    public const string Admin = "AdminPolicy";
    public const string RegistrationClient = "RegistrationClientPolicy";
    public const string OrderRateLimit = "orderPolicy";

    // The two kinds of tokens we accept
    public const string DefaultScheme = "Default";
    public const string RegistrationScheme = "M2M_UserRegister";
}

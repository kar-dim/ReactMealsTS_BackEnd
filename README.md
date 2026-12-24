# ReactMealsTS_BackEnd

This repository contains the **backend** implementation (in both .NET and Java) for my custom version of [Maximilian Schwarzmüller’s React Meals](https://www.udemy.com/course/react-the-complete-guide-incl-redux/) project (as of 2023).

**Frontend repo**: [ReactMealsTS_FrontEnd](https://github.com/kar-dim/ReactMealsTS_FrontEnd)

---

## Features

- **Runs on your own computer.** NGROK can give it a public address during development, but it's off by default.
- **EF Core** with SQL Server for database access and persistence (.NET version).
- **Auth0 Integration** for authentication and authorization:
  - User registration and login
  - Claims and policies
  - M2M (machine-to-machine) access tokens

---

## Technologies

### .NET Core (default)

- Uses EF Core and SQL Server.
- Set `Auth0__M2M_ClientSecret` as an environment secret, or place the secret value alone in `m2m_secret.txt` at the app content root for local development.

### Java Spring Boot (branch: `spring`)

- Uses Spring Boot with JPA (Hibernate) + HikariCP, by default connects to the same local MS SQL Server as the .NET implementation (uses different database).
- Auth0 secret and its various properties should be stored in a `secret.properties` file.

**Note: for both technologies, the above Auth0 files are excluded from version control for security reasons, they must be created manually**

#### Auth0 Configuration (`secret.properties`) for Spring implementation

Place this file at:

```
C:\Users\{YourUsername}\.auth0
```

And define the following properties:

```properties
auth0.domain=...
auth0.audience=...
auth0.m2maudience=...
auth0.m2m_clientid=...
auth0.m2m_clientsecret=...
```

---

## Getting Started

1. Clone this repository.
2. Checkout the appropriate branch (`master` for .NET or `spring` for Java).
3. Configure your Auth0 secrets as described above.
4. Start the backend server.
5. Launch the frontend described at [ReactMealsTS_FrontEnd](https://github.com/kar-dim/ReactMealsTS_FrontEnd).


### Configuration

- `Auth0:M2M_RegistrationClientID`: the client ID of the Auth0 Action. `CreateUser` accepts only tokens whose `azp` or `client_id` claim matches it. Defaults to `Auth0:M2M_ClientID`.
- `Images:Directory`: a writable, persistent directory for the dish images. Defaults to `Images` under the app content root. Copy the existing images into it when changing it.
- Addresses: `launchSettings.json` sets them during development (use the `https` profile for `https://localhost:7008`). A published app listens on `http://localhost:5179`, see `appsettings.Production.json`. The API doesn't redirect http to https. Use the https address directly.

### Tests

Run `dotnet test --solution ReactMeals_WebApi.sln`. The tests need no SQL Server, Auth0 account or secret.

---

## API behaviour worth knowing

- **Limits:** each user can send 5 orders and 120 requests in total per minute. An order can have up to 100 of each dish.
- **Only a frontend on `localhost`** can call the API from a browser. The list of addresses is in `Program.cs`.
- **`Idempotency-Key`** (optional header of `POST api/Dishes/Order`, a GUID): repeating a request with the same key does not create a second order. Use a new key for each cart: the same key with different dishes returns 409.
- **`GET api/Dishes/GetUserOrders`** returns one page of orders, newest first. Use `?page=1&pageSize=20` to pick the page. `hasMore` tells if there are more pages.
- **Deleting a user** removes them from Auth0, and clears their personal data in the database. The row and its orders stay, and access tokens issued before the deletion are rejected. Admins can't delete themselves.

---

## Notes

- Do **not** commit any secret files (like `secret.properties` or `m2m_secret.txt`) to version control.
- NGROK is off by default. Setting `ngrok:enabled` to `true` in `appsettings.json` makes the API public while it runs in Development.

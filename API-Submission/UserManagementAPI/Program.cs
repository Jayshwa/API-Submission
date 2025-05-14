using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Threading.Tasks;

var builder = WebApplication.CreateBuilder(args);

// Enables the generation of OpenAPI specification and Swagger UI for API documentation.
builder.Services.AddOpenApi();

var app = builder.Build();

// In development environments, this enables the Swagger UI, allowing developers to explore and test the API.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Forces all HTTP requests to be redirected to HTTPS. This ensures secure communication.
app.UseHttpsRedirection();

// Configures middleware to handle exceptions that occur during request processing.
// If an unhandled exception happens, it will set the response status code to 500 (Internal Server Error)
// and return a JSON response with a generic error message.
app.UseExceptionHandler(appError => appError.Run(async context =>
{
    context.Response.StatusCode = 500;
    context.Response.ContentType = "application/json";
    await context.Response.WriteAsJsonAsync(new { error = "Internal server error." });
}));

// This middleware handles authentication. It checks for an 'Authorization' header in the incoming request.
app.Use(async (context, next) =>
{
    // If the 'Authorization' header is missing, it responds with a 401 Unauthorized status code
    // and a JSON error message indicating that a token is required.
    if (!context.Request.Headers.TryGetValue("Authorization", out var authorizationHeader))
    {
        context.Response.StatusCode = 401;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new { error = "Unauthorized: Missing token." });
        return; // Stops further processing of the request.
    }

    // Extracts the token from the 'Authorization' header, assuming a 'Bearer' scheme.
    var token = authorizationHeader.ToString().Replace("Bearer ", "").Trim();

    // Calls a function (IsValidToken) to validate the extracted token.
    // In a real application, this would involve checking against a database, JWT validation, etc.
    if (IsValidToken(token))
    {
        // If the token is valid, it allows the request to proceed to the next middleware in the pipeline.
        await next.Invoke(context);
    }
    else
    {
        // If the token is invalid, it responds with a 401 Unauthorized status code
        // and a JSON error message indicating that the token is not valid.
        context.Response.StatusCode = 401;
        context.Response.ContentType = "application/json";
        await context.Response.WriteAsJsonAsync(new { error = "Unauthorized: Invalid token." });
    }
});

// This middleware logs information about each HTTP request and response.
app.Use(async (context, next) =>
{
    // Captures the HTTP method (GET, POST, etc.) and the requested path (URL).
    var method = context.Request.Method;
    var path = context.Request.Path.Value;

    // Intercepts the response body to log its content.
    var originalResponseBody = context.Response.Body;
    using var responseBody = new MemoryStream();
    context.Response.Body = responseBody;

    // Allows the next middleware (and eventually the endpoint) to process the request and generate a response.
    await next.Invoke(context);

    // Reads the content of the response body from the intercepted stream.
    context.Response.Body.Seek(0, SeekOrigin.Begin);
    var responseBodyContent = await new StreamReader(context.Response.Body).ReadToEndAsync();
    context.Response.Body.Seek(0, SeekOrigin.Begin);
    await responseBody.CopyToAsync(originalResponseBody);

    // Gets the HTTP status code of the response.
    var statusCode = context.Response.StatusCode;

    // Logs the HTTP method, path, status code, and the content of the response body to the console.
    Console.WriteLine($"HTTP {method} {path} - Status Code: {statusCode} - Response Body: {responseBodyContent}");
});

// A simple in-memory storage for user data. In a real application, this would likely be a database.
var users = new List<User>
{
    new User { Id = 1, Name = "Alice", Email = "alice@example.com" },
    new User { Id = 2, Name = "Bob", Email = "bob@example.com" }
};

// A helper function to check if a given email string has a valid format.
bool IsValidEmail(string email)
{
    try
    {
        var addr = new MailAddress(email);
        return addr.Address == email;
    }
    catch
    {
        return false;
    }
}

// A helper function to check if a given token is valid.
// In a real-world scenario, this would involve more complex logic,
// such as verifying a JWT signature or checking against a stored list of valid tokens.
bool IsValidToken(string token)
{
    // For this example, we simply consider the token "valid-token" as valid.
    return token == "valid-token";
}

// Defines an API endpoint that responds to GET requests at the '/users' path.
// It returns the entire list of users as a JSON response.
app.MapGet("/users", () => users);

// Defines an API endpoint that responds to GET requests at the '/users/{id}' path,
// where '{id}' is an integer representing the user's ID.
app.MapGet("/users/{id:int}", (int id) =>
{
    // Attempts to find a user in the 'users' list whose ID matches the provided 'id'.
    var user = users.FirstOrDefault(u => u.Id == id);
    // If a user is found, it returns a 200 OK response with the user data as JSON.
    // If no user is found, it returns a 404 Not Found response with a JSON message.
    return user is not null
        ? Results.Ok(user)
        : Results.NotFound(new { message = $"User with id {id} not found." });
});

// Defines an API endpoint that responds to POST requests at the '/users' path.
// It's designed to add a new user to the 'users' list.
app.MapPost("/users", (User newUser) =>
{
    // --- Data Validation ---
    // Checks if the 'Name' property of the 'newUser' is null or whitespace.
    if (string.IsNullOrWhiteSpace(newUser.Name))
        return Results.BadRequest(new { message = "Name is required." });

    // Checks if the 'Email' property of the 'newUser' is null or whitespace or not a valid email format.
    if (string.IsNullOrWhiteSpace(newUser.Email) || !IsValidEmail(newUser.Email))
        return Results.BadRequest(new { message = "A valid email is required." });

    // Checks if a user with the same email already exists in the 'users' list.
    if (users.Any(u => u.Email == newUser.Email))
        return Results.BadRequest(new { message = "Email must be unique." });
    // --- End Data Validation ---

    // Assigns a new unique ID to the new user.
    newUser.Id = users.Count > 0 ? users.Max(u => u.Id) + 1 : 1;
    // Adds the new user to the in-memory list.
    users.Add(newUser);
    // Returns a 201 Created response with the URI of the newly created user.
    return Results.Created($"/users/{newUser.Id}", newUser);
});

// Defines an API endpoint that responds to PUT requests at the '/users/{id}' path,
// where '{id}' is an integer representing the ID of the user to update.
app.MapPut("/users/{id:int}", (int id, User updatedUser) =>
{
    // Attempts to find the user with the specified 'id' in the 'users' list.
    var user = users.FirstOrDefault(u => u.Id == id);
    // If the user is not found, it returns a 404 Not Found response.
    if (user is null)
        return Results.NotFound(new { message = $"User with id {id} not found." });

    // --- Data Validation ---
    // Checks if the 'Name' property of the 'updatedUser' is null or whitespace.
    if (string.IsNullOrWhiteSpace(updatedUser.Name))
        return Results.BadRequest(new { message = "Name is required." });

    // Checks if the 'Email' property of the 'updatedUser' is null or whitespace or not a valid email format.
    if (string.IsNullOrWhiteSpace(updatedUser.Email) || !IsValidEmail(updatedUser.Email))
        return Results.BadRequest(new { message = "A valid email is required." });

    // Checks if a user with the same email already exists in the 'users' list, excluding the user being updated.
    if (users.Any(u => u.Email == updatedUser.Email && u.Id != id))
        return Results.BadRequest(new { message = "Email must be unique." });
    // --- End Data Validation ---

    // Updates the properties of the existing user with the values from 'updatedUser'.
    user.Name = updatedUser.Name;
    user.Email = updatedUser.Email;
    // Returns a 204 No Content response, indicating a successful update with no response body.
    return Results.NoContent();
});

// Defines an API endpoint that responds to DELETE requests at the '/users/{id}' path,
// where '{id}' is an integer representing the ID of the user to delete.
app.MapDelete("/users/{id:int}", (int id) =>
{
    // Attempts to find the user with the specified 'id' in the 'users' list.
    var user = users.FirstOrDefault(u => u.Id == id);
    // If the user is not found, it returns a 404 Not Found response.
    if (user is null)
        return Results.NotFound(new { message = $"User with id {id} not found." });

    // Removes the found user from the 'users' list.
    users.Remove(user);
    // Returns a 204 No Content response, indicating a successful deletion with no response body.
    return Results.NoContent();
});

var summaries = new[]
{
    "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
};

// Defines an example API endpoint that responds to GET requests at the '/weatherforecast' path.
// It generates and returns a list of weather forecast data.
app.MapGet("/weatherforecast", () =>
{
    var forecast = Enumerable.Range(1, 5).Select(index =>
        new WeatherForecast
        (
            DateOnly.FromDateTime(DateTime.Now.AddDays(index)),
            Random.Shared.Next(-20, 55),
            summaries[Random.Shared.Next(summaries.Length)]
        ))
        .ToArray();
    return forecast;
})
.WithName("GetWeatherForecast"); // Gives the endpoint a name for potential use in routing or linking.

// Starts the ASP.NET Core application and listens for incoming HTTP requests.
app.Run();

// Defines a record (a concise way to create immutable data types) for representing weather forecast information.
record WeatherForecast(DateOnly Date, int TemperatureC, string? Summary)
{
    // Defines a calculated property to convert Celsius to Fahrenheit.
    public int TemperatureF => 32 + (int)(TemperatureC / 0.5556);
}

// Defines a record for representing user information.
record User
{
    public int Id { get; set; }
    public string Name { get; set; } = default!;
    public string Email { get; set; } = default!;
}
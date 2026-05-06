using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);

// --- תרגיל 1 חלק ב': קריאת כתובת הבסיס מתוך appsettings.json ---
// מוודא שהכתובת לא "קשה" בקוד אלא נמשכת מהקונפיגורציה
builder.Services.AddHttpClient("UsersService", client =>
{
    var baseUrl = builder.Configuration["Services:UsersService"] ?? "http://127.0.0.1:5002";
    client.BaseAddress = new Uri(baseUrl);
});

var app = builder.Build();

// --- תרגיל 2: Saga Pattern — כתיבת הפיצוי (Compensation) ---
// התרחיש: הזמנה עוברת 3 שלבים. שלב 3 נכשל, וצריך לבטל את 1 ו-2
app.MapPost("/execute-saga", (int id) => {
    try
    {
        // שלבים 1 ו-2 מצליחים
        ReserveStock(id);   
        CreateOrder(id);    

        // שלב 3 - זורק שגיאה בכוונה כדי לבדוק את הפיצוי
        ChargePayment(id);  
    }
    catch (Exception ex)
    {
        // מנגנון הפיצוי - הרצה בסדר הפוך (ביטול שלב 2 ואז שלב 1)
        Console.WriteLine($"[SAGA FAILURE] {ex.Message}");
        
        CancelOrder(id);    // פיצוי לשלב 2
        ReleaseStock(id);   // פיצוי לשלב 1[cite: 1]

        // השגיאה המקורית ממשיכה "לבעבע" למעלה אחרי הפיצוי[cite: 1]
        return Results.Problem("Saga failed. Compensation executed.");
    }
    return Results.Ok("Saga completed successfully.");
});

// --- תרגיל 3: API Composition — העשרת התגובה ---
// דרישה: שימוש ב-Task.WhenAll כדי לבצע קריאות במקביל[cite: 1]
app.MapGet("/sale-details/{id}", async (int id, IHttpClientFactory factory) => {
    var client = factory.CreateClient("UsersService");
    
    // הגדרת המשימות (Tasks) מבלי לחכות להן עדיין[cite: 1]
    var orderTask = Task.FromResult(new { OrderId = id, Total = 299.99 }); // נתונים מקומיים
    var userTask = client.GetStringAsync($"/users/{id}"); // קריאה לשירות חיצוני[cite: 1]

    try 
    {
        // הרצת שתי המשימות במקביל[cite: 1]
        await Task.WhenAll(orderTask, userTask);

        return Results.Ok(new {
            OrderId = orderTask.Result.OrderId,
            Total = orderTask.Result.Total,
            CustomerName = userTask.Result // העשרת התגובה בשם הלקוח[cite: 1]
        });
    }
    catch 
    {
        // בונוס תרגיל 3: טיפול במצב שהשירות למטה - החזרת null במקום קריסה[cite: 1]
        return Results.Ok(new {
            OrderId = id,
            Total = 299.99,
            CustomerName = (string)null,
            Message = "UserService down - partial response returned."
        });
    }
});

// פונקציות עזר לתרגיל 2[cite: 1]
void ReserveStock(int id) => Console.WriteLine($"[Step 1] Stock reserved for ID {id}");
void CreateOrder(int id) => Console.WriteLine($"[Step 2] Order created for ID {id}");
void ChargePayment(int id) => throw new Exception("Step 3: PaymentException!"); 
void CancelOrder(int id) => Console.WriteLine($"[Compensate] Step 2 Cancelled: Order {id} deleted.");
void ReleaseStock(int id) => Console.WriteLine($"[Compensate] Step 1 Cancelled: Stock {id} released.");

app.Run();
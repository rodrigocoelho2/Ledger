/*
    BudgetList
    Every category a person set a monthly budget for.
*/
CREATE PROCEDURE [dbo].[BudgetList]
    @UserUniqueID UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    SET TRANSACTION ISOLATION LEVEL READ COMMITTED;

    SELECT b.[Category],
           b.[Amount]
    FROM [dbo].[CategoryBudget] b
    INNER JOIN [dbo].[User] u ON u.[UserID] = b.[UserID]
    WHERE u.[UserUniqueID] = @UserUniqueID
    ORDER BY b.[Category];
END

/*
    BudgetSave
    Sets the monthly budget of a category. NULL @Amount removes it.
*/
CREATE PROCEDURE [dbo].[BudgetSave]
    @UserUniqueID UNIQUEIDENTIFIER,
    @Category     VARCHAR (32),
    @Amount       DECIMAL (14, 2)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE @UserID BIGINT = (SELECT [UserID] FROM [dbo].[User] WHERE [UserUniqueID] = @UserUniqueID);
    IF @UserID IS NULL
        RETURN;

    BEGIN TRANSACTION;

    DELETE FROM [dbo].[CategoryBudget] WITH (UPDLOCK, HOLDLOCK)
    WHERE [UserID] = @UserID
      AND [Category] = @Category;

    IF @Amount IS NOT NULL
    BEGIN
        INSERT INTO [dbo].[CategoryBudget] ([UserID], [Category], [Amount])
        VALUES (@UserID, @Category, @Amount);
    END

    COMMIT TRANSACTION;
END

CREATE TABLE [dbo].[CategoryBudget]
(
    [UserID]   BIGINT          NOT NULL,
    [Category] VARCHAR (32)    NOT NULL,
    [Amount]   DECIMAL (14, 2) NOT NULL,
    CONSTRAINT [PK_CategoryBudget] PRIMARY KEY CLUSTERED ([UserID] ASC, [Category] ASC),
    CONSTRAINT [FK_CategoryBudget_User] FOREIGN KEY ([UserID]) REFERENCES [dbo].[User] ([UserID]) ON DELETE CASCADE,
    CONSTRAINT [CK_CategoryBudget_Amount] CHECK ([Amount] > 0)
);
GO

EXECUTE sp_addextendedproperty @name = N'MS_Description', @value = N'The most a person wants to spend in one category of personal outflows, every month (the same budget repeats each month). Category is a key of the fixed list in Ledger.Library. A category without a row has no budget.',
    @level0type = N'SCHEMA', @level0name = N'dbo', @level1type = N'TABLE', @level1name = N'CategoryBudget';

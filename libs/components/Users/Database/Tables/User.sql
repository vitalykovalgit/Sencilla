
CREATE TABLE [sec].[User] 
(
	[Id]                UNIQUEIDENTIFIER NOT NULL DEFAULT NEWSEQUENTIALID(),

    -- NOT NULL, because the entity is: User.Phone is a non-nullable `long` and 0 is «no phone»
    -- everywhere (ToUser, EfUserStore). A NULL here is not a missing phone, it is a
    -- SqlNullValueException from the materializer — for that user on EVERY request, and for
    -- every list that pages over the row. Only raw SQL ever wrote one; now it cannot.
    [Phone]             BIGINT NOT NULL DEFAULT 0,
    [PhoneConf]         BIT NOT NULL DEFAULT 0,

    [Email]             NVARCHAR (255)  NULL,
    [EmailConf]         BIT NOT NULL DEFAULT 0,

    [FirstName]         NVARCHAR (255)  NULL,
    [LastName]          NVARCHAR (255)  NULL,
    [FatherName]        NVARCHAR (255)  NULL,

    [Pic]               NVARCHAR (1024) NULL,

    [Gender]            TINYINT NULL,
    [Status]            TINYINT NULL,
    [Type]              TINYINT NULL,

    [Comments]          NVARCHAR(1024) NULL,
    [Attrs]             NVARCHAR(4000) NULL,
    
	[BirthDate]         DATETIME2  NULL,
	[CreatedDate]       DATETIME2  NOT NULL DEFAULT GETUTCDATE(),
    [UpdatedDate]       DATETIME2  NOT NULL DEFAULT GETUTCDATE(),
    [DeletedDate]       DATETIME2  NULL,
    -- Last password set / reset / removal; sessions issued before it are rejected (Sencilla.Authentication cookie validator).
    [CredentialsChangedAt] DATETIME2 NULL,

    CONSTRAINT [PK_User]         PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [FK_User_Type]    FOREIGN KEY ([Type])   REFERENCES [sec].[UserType](Id),
    CONSTRAINT [FK_User_Status]  FOREIGN KEY ([Status]) REFERENCES [sec].[UserStatus](Id),
    CONSTRAINT [FK_User_Gender]  FOREIGN KEY ([Gender]) REFERENCES [sec].[UserGender](Id),

    -- A confirmed phone belongs to one live account; a typed (unconfirmed) phone may repeat, 0 «no phone» too.
    -- A deleted account keeps its phone and address for the orders that name the person, but owns neither: the same
    -- person may sign up again as a new account.
    INDEX [UX_User_Phone] UNIQUE NONCLUSTERED ([Phone]) WHERE [PhoneConf] = 1 AND [DeletedDate] IS NULL,

    -- Email is optional (social-only accounts may have none / a relay); unique only when present, among live accounts.
    INDEX [UX_User_Email] UNIQUE NONCLUSTERED ([Email]) WHERE [Email] IS NOT NULL AND [DeletedDate] IS NULL,
    INDEX [IX_User_Email] NONCLUSTERED ([Email])
)

CREATE TABLE [sec].[Role]
(
	[Id]     INT            NOT NULL IDENTITY(100, 1),
    [Name]   NVARCHAR(255)  NULL,
    -- Inheritance: this role additionally grants everything its parent grants
    -- (transitive; e.g. Owner ⊃ Editor ⊃ Viewer). A role's SCOPE is not stored here —
    -- it is where the role is held: globally (sec.UserRole) or on a row ([SecureWith]
    -- role tables such as ProjectUser).
    [Parent] INT            NULL,
    -- Translation key of a code-seeded role's title; NULL for a role an administrator named.
    -- Last, so adding it to a live table is an ALTER, not a rebuild.
    [NameKey] NVARCHAR(100) NULL,
    CONSTRAINT [PK_Role]        PRIMARY KEY CLUSTERED ([Id] ASC),
    CONSTRAINT [FK_Role_Parent] FOREIGN KEY ([Parent]) REFERENCES [sec].[Role]([Id]),
)

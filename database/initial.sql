IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE TABLE [Users] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        [Email] nvarchar(254) NOT NULL,
        [PasswordHash] nvarchar(512) NOT NULL,
        [Role] nvarchar(20) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Users_Role] CHECK ([Role] IN ('Organizer','Customer'))
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE TABLE [Events] (
        [Id] uniqueidentifier NOT NULL,
        [OrganizerId] uniqueidentifier NOT NULL,
        [Title] nvarchar(120) NOT NULL,
        [Description] nvarchar(2000) NOT NULL,
        [Venue] nvarchar(200) NOT NULL,
        [StartsAt] datetimeoffset NOT NULL,
        [Capacity] int NOT NULL,
        [Sold] int NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [Version] bigint NOT NULL,
        [InventoryVersion] bigint NOT NULL,
        [Benchmark] bit NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_Events] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Events_Inventory] CHECK ([Capacity] BETWEEN 1 AND 1000000 AND [Sold] BETWEEN 0 AND [Capacity]),
        CONSTRAINT [CK_Events_Status] CHECK ([Status] IN ('Open','Cancelled')),
        CONSTRAINT [FK_Events_Users_OrganizerId] FOREIGN KEY ([OrganizerId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE TABLE [Bookings] (
        [Id] uniqueidentifier NOT NULL,
        [EventId] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [Quantity] int NOT NULL,
        [RequestKey] nvarchar(128) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_Bookings] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Bookings_Quantity] CHECK ([Quantity] BETWEEN 1 AND 10),
        CONSTRAINT [FK_Bookings_Events_EventId] FOREIGN KEY ([EventId]) REFERENCES [Events] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Bookings_Users_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE TABLE [EmailJobs] (
        [Id] uniqueidentifier NOT NULL,
        [EventId] uniqueidentifier NOT NULL,
        [CustomerId] uniqueidentifier NOT NULL,
        [BookingId] uniqueidentifier NULL,
        [Type] nvarchar(30) NOT NULL,
        [Recipient] nvarchar(254) NOT NULL,
        [Subject] nvarchar(200) NOT NULL,
        [TextBody] nvarchar(4000) NOT NULL,
        [DedupeKey] nvarchar(200) NOT NULL,
        [State] nvarchar(20) NOT NULL,
        [Attempts] int NOT NULL,
        [AvailableAt] datetimeoffset NOT NULL,
        [LeaseUntil] datetimeoffset NULL,
        [LeaseToken] uniqueidentifier NULL,
        [ProviderMessageId] nvarchar(250) NULL,
        [LastError] nvarchar(200) NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [SentAt] datetimeoffset NULL,
        CONSTRAINT [PK_EmailJobs] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_EmailJobs_Bookings_BookingId] FOREIGN KEY ([BookingId]) REFERENCES [Bookings] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_EmailJobs_Events_EventId] FOREIGN KEY ([EventId]) REFERENCES [Events] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_EmailJobs_Users_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Bookings_CustomerId_CreatedAt] ON [Bookings] ([CustomerId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Bookings_CustomerId_RequestKey] ON [Bookings] ([CustomerId], [RequestKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Bookings_EventId_CustomerId] ON [Bookings] ([EventId], [CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_EmailJobs_BookingId] ON [EmailJobs] ([BookingId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_EmailJobs_CustomerId_CreatedAt] ON [EmailJobs] ([CustomerId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_EmailJobs_DedupeKey] ON [EmailJobs] ([DedupeKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_EmailJobs_EventId_CreatedAt] ON [EmailJobs] ([EventId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_EmailJobs_State_AvailableAt_LeaseUntil] ON [EmailJobs] ([State], [AvailableAt], [LeaseUntil]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Events_Benchmark_Status_StartsAt] ON [Events] ([Benchmark], [Status], [StartsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Events_OrganizerId_StartsAt] ON [Events] ([OrganizerId], [StartsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Users_Email] ON [Users] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261220060359_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261220060359_InitialCreate', N'10.0.16');
END;

COMMIT;
GO


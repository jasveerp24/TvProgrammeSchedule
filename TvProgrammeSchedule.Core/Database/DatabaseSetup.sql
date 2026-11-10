IF DB_ID(N'TvProgrammeSchedulingDB') IS NULL
BEGIN
    CREATE DATABASE TvProgrammeSchedulingDB;
END;
GO

USE TvProgrammeSchedulingDB;
GO

IF OBJECT_ID(N'dbo.Users', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.Users
    (
        UserId INT IDENTITY(1,1) NOT NULL,
        Username NVARCHAR(50) NOT NULL,
        PasswordHash NVARCHAR(512) NOT NULL,
        Role INT NOT NULL,

        CONSTRAINT PK_Users PRIMARY KEY (UserId),
        CONSTRAINT UQ_Users_Username UNIQUE (Username),
        CONSTRAINT CK_Users_Username
            CHECK (LEN(LTRIM(RTRIM(Username))) > 0),
        CONSTRAINT CK_Users_PasswordHash
            CHECK (LEN(LTRIM(RTRIM(PasswordHash))) > 0),
        CONSTRAINT CK_Users_Role CHECK (Role IN (0, 1, 2))
    );
END;
GO
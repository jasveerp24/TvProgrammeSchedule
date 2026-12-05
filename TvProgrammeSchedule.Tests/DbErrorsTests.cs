using System;
using System.Reflection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TvProgrammeSchedulingSystem.Data;

namespace TvProgrammeSchedule.Tests;

[TestClass]
public class DbErrorsTests
{
    [TestMethod]
    [DataRow(2601, true, false)]
    [DataRow(2627, true, false)]
    [DataRow(547, false, true)]
    [DataRow(1205, false, false)]
    public void SqlErrorNumberIsClassifiedCorrectly(
        int number, bool expectedDuplicate, bool expectedInUse)
    {
        SqlException sql = SqlExceptionFactory.Create(number);
        var error = new DbUpdateException("Save failed.", sql);

        Assert.AreEqual(number, sql.Number);
        Assert.AreEqual(expectedDuplicate, DbErrors.IsDuplicate(error));
        Assert.AreEqual(expectedInUse, DbErrors.IsInUse(error));
    }

    [TestMethod]
    public void NonSqlInnerExceptionIsNotClassified()
    {
        var error = new DbUpdateException("Save failed.", new InvalidOperationException());

        Assert.IsFalse(DbErrors.IsDuplicate(error));
        Assert.IsFalse(DbErrors.IsInUse(error));
    }

    [TestMethod]
    public void MissingInnerExceptionIsNotClassified()
    {
        var error = new DbUpdateException("Save failed.");

        Assert.IsFalse(DbErrors.IsDuplicate(error));
        Assert.IsFalse(DbErrors.IsInUse(error));
    }


    [TestMethod]
    public void DuplicateSqlErrorIsFoundWhenNestedInsideProviderWrappers()
    {
        SqlException sql = SqlExceptionFactory.Create(2627);
        var wrapped = new DbUpdateException(
            "Save failed.", new InvalidOperationException("EF/provider wrapper", sql));

        Assert.IsTrue(DbErrors.IsDuplicate(wrapped));
        Assert.IsFalse(DbErrors.IsInUse(wrapped));
    }

    [TestMethod]
    public void ForeignKeySqlErrorIsFoundWhenNestedInsideProviderWrappers()
    {
        SqlException sql = SqlExceptionFactory.Create(547);
        var wrapped = new DbUpdateException(
            "Save failed.", new InvalidOperationException("EF/provider wrapper", sql));

        Assert.IsFalse(DbErrors.IsDuplicate(wrapped));
        Assert.IsTrue(DbErrors.IsInUse(wrapped));
    }

    [TestMethod]
    public void DatabaseExceptionDetectionWalksNestedAndAggregateExceptions()
    {
        var providerFailure = new DbUpdateException(
            "Raw provider message", new InvalidOperationException("provider wrapper"));
        var error = new AggregateException(
            "Multiple operations failed.", new InvalidOperationException("outer", providerFailure));

        Assert.IsTrue(DbErrors.ContainsDatabaseException(error));
        Assert.IsFalse(DbErrors.ContainsDatabaseException(
            new InvalidOperationException("ordinary application error")));
    }

    // SqlException has no public constructor. Keep the internal API dependency
    // in this test helper, as required by section 5 of the DbErrors task guide.
    private static class SqlExceptionFactory
    {
        public static SqlException Create(int number)
        {
            SqlError sqlError = CreateError(number);
            var errors = (SqlErrorCollection)(
                Activator.CreateInstance(typeof(SqlErrorCollection), nonPublic: true)
                ?? throw new InvalidOperationException("Cannot create SqlErrorCollection."));

            MethodInfo add = typeof(SqlErrorCollection).GetMethod(
                "Add", BindingFlags.Instance | BindingFlags.NonPublic,
                binder: null, types: new[] { typeof(SqlError) }, modifiers: null)
                ?? throw new InvalidOperationException("SqlClient's internal Add method changed.");
            add.Invoke(errors, new object[] { sqlError });

            MethodInfo create = typeof(SqlException).GetMethod(
                "CreateException", BindingFlags.Static | BindingFlags.NonPublic,
                binder: null,
                types: new[] { typeof(SqlErrorCollection), typeof(string) },
                modifiers: null)
                ?? throw new InvalidOperationException(
                    "SqlClient's internal CreateException method changed. Update this test helper.");

            return (SqlException)(create.Invoke(null, new object[] { errors, "16.0" })
                ?? throw new InvalidOperationException("Cannot create SqlException."));
        }

        private static SqlError CreateError(int number)
        {
            foreach (ConstructorInfo constructor in typeof(SqlError).GetConstructors(
                BindingFlags.Instance | BindingFlags.NonPublic))
            {
                ParameterInfo[] parameters = constructor.GetParameters();
                if (parameters.Length < 7 || parameters[0].ParameterType != typeof(int))
                    continue;

                var arguments = new object?[parameters.Length];
                bool supported = true;
                for (int i = 0; i < parameters.Length; i++)
                {
                    Type type = parameters[i].ParameterType;
                    if (i == 0) arguments[i] = number;
                    else if (type == typeof(byte)) arguments[i] = (byte)0;
                    else if (type == typeof(int)) arguments[i] = 0;
                    else if (type == typeof(uint)) arguments[i] = 0u;
                    else if (type == typeof(string)) arguments[i] = "DbErrors unit test";
                    else if (parameters[i].HasDefaultValue)
                        arguments[i] = parameters[i].DefaultValue;
                    else if (!type.IsValueType) arguments[i] = null;
                    else
                    {
                        supported = false;
                        break;
                    }
                }

                if (supported)
                    return (SqlError)constructor.Invoke(arguments);
            }

            throw new InvalidOperationException(
                "SqlClient's internal SqlError constructors changed. Update this test helper.");
        }
    }
}

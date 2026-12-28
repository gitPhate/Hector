# Hector

A set of .NET libraries, including provider-specific data access and the harness that tests it against real databases.

## Language

### Database testing

**Provider**:
The support for one database engine (SQL Server, PostgreSQL, Oracle).
_Avoid_: Driver, dialect

**Test Database**:
A private database that the tests holding its **Lease** share with nobody else.
_Avoid_: Schema, instance

**Template**:
The prepared database from which every **Test Database** of a shared server is copied.
_Avoid_: Master, seed database

**Lease**:
The temporary right to use one **Test Database**, normally held by a test class for its whole run.
_Avoid_: Connection, session

using System;

namespace MirDB
{
    [Flags]
    public enum SessionMode
    {
        None = 0,
        System = 1,
        Users = 2,
        Both = System | Users,
        // Load both System.db and Users.db without enabling saves or migration write-back.
        ReadOnly = 4
    }

    [AttributeUsage(AttributeTargets.Class)]
    public class UserObjectAttribute : Attribute
    {

    }

    [AttributeUsage(AttributeTargets.Property)]
    public class IgnorePropertyAttribute : Attribute
    {

    }

    [AttributeUsage(AttributeTargets.Property)]
    public class MigrationPropertyAttribute : Attribute
    {
        public string PropertyName { get; }

        public MigrationPropertyAttribute(string propertyName)
        {
            PropertyName = propertyName;
        }
    }

    [AttributeUsage(AttributeTargets.Property)]
    public class AssociationAttribute : Attribute
    {
        public string Identity { get; }
        public bool Aggregate { get; }

        public AssociationAttribute(string identity)
        {
            Identity = identity;
        }
        public AssociationAttribute(bool aggregate)
        {
            Aggregate = aggregate;
        }
        public AssociationAttribute(string identity, bool aggregate)
        {
            Identity = identity;
            Aggregate = aggregate;
        }
    }

    [AttributeUsage(AttributeTargets.Property)]
    public class IsIdentityAttribute : Attribute
    {

    }
}

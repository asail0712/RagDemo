using System;
using System.Collections.Generic;

namespace MedIE
{
    [Serializable]
    public class Evidence
    {
        public int start;
        public int end;
        public string snippet;
    }

    [Serializable]
    public class Diagnosis
    {
        public string text;
        public string code_system;
        public string code;          // 可能為 null
        public Evidence evidence;
    }

    [Serializable]
    public class Procedure
    {
        public string text;
        public string code_system;
        public string code;          // 可能為 null
        public string date;          // yyyy-MM-dd 或 null
        public Evidence evidence;
    }

    [Serializable]
    public class InjuryCause
    {
        public string category;      // 交通事故 / 意外 / null
        public string detail;        // 原文片段
        public Evidence evidence;
    }

    [Serializable]
    public class EncounterType
    {
        public string type;          // 住院 / 急診 / 門診 / 未知
        public string admit_date;
        public string discharge_date;
        public int? length_of_stay_days;
        public Evidence evidence;
    }

    [Serializable]
    public class PastHistoryItem
    {
        public string text;
        public Evidence evidence;
    }

    [Serializable]
    public class Medication
    {
        public string name;
        public Dose dose;
        public string route;
        public string frequency;
        public Evidence evidence;

        [Serializable]
        public class Dose
        {
            public double? value;
            public string unit;
        }
    }

    [Serializable]
    public class Charge
    {
        public string item;
        public int amount_ntd;
        public Evidence evidence;
    }

    [Serializable]
    public class Facts
    {
        public List<Diagnosis> diagnoses = new();
        public List<Procedure> procedures = new();
        public InjuryCause injury_cause;     // 可為 null
        public EncounterType encounter_type; // 可為 null
        public string surgery_date;          // 可為 null
        public bool? pregnant;               // 可為 null
        public List<PastHistoryItem> past_history = new();
        public List<Medication> medications = new();
        public List<Charge> charges = new();
    }

    [Serializable]
    public class ExtractionDocument
    {
        public string case_id;
        public Facts facts = new();
        public string raw_offsets_encoding = "UTF-16";
    }
}

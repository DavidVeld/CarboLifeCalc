using Autodesk.Revit.DB;
using CarboLifeRevitCompat;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.UI;
using CarboLifeAPI;
using CarboLifeAPI.Data;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace CarboLifeRevit
{
    public static class CarboRevitUtils
    {
        /// <summary>
        /// This is the main function to form a carbo element based on a Revit Input.
        /// </summary>
        /// <param name="doc">Document</param>
        /// <param name="el">Element</param>
        /// <param name="materialIds"></param>
        /// <param name="settings"></param>
        /// <returns></returns>
        internal static CarboElement getNewCarboElement(Document doc, Element el, ElementId materialId ,CarboGroupSettings settings)
        {

            CarboElement result = new CarboElement();
            CarboElement newCarboElement = new CarboElement();

            if (materialId == null)
                return null;

                try
                {
                    newCarboElement = getNewElementProps(el, doc, settings);
                if (newCarboElement == null)
                    return null;


                Material ImportedMaterial = null;
                string importedMaterialName = "";
                string importedMaterialCategoryName = "";

                double setVolume = 0;
                double setArea = 0;

                ImportedMaterial = doc.GetElement(materialId) as Material;

                //MaterialCategoryName

                //MaterialCategoryName
                if (ImportedMaterial != null )
                {
                    importedMaterialName = ImportedMaterial.Name.ToString();

                    if (ImportedMaterial.MaterialClass != "")
                    {
                        importedMaterialCategoryName = ImportedMaterial.MaterialClass;
                    }
                    else if(ImportedMaterial.MaterialCategory != "")
                    { 
                        importedMaterialCategoryName = ImportedMaterial.MaterialCategory;
                    }
                }
                //Volume
                double volumeCubicFt = el.GetMaterialVolume(materialId);
                setVolume = Utils.convertToCubicMtrs(volumeCubicFt);

                double area = el.GetMaterialArea(materialId,false);
                setArea = Utils.convertToSqreMtrs(area);

                //If it passed it matches all criteria:
                newCarboElement.MaterialName = importedMaterialName;
                newCarboElement.MaterialCategoryName = importedMaterialCategoryName;
                newCarboElement.Volume = Math.Round(setVolume, 4);
                newCarboElement.Area = Math.Round(setArea, 4);

                //A layered correction ("[1]*0.30") becomes this material's own formula.
                applyLayerCorrection(doc, el, newCarboElement, materialId.LongValue().ToString());

            }
            catch
                {
                    report.Unread.Add(el.Id.LongValue());
                    return null;
                }

                if (newCarboElement != null && newCarboElement.Volume > 0)
                {
                    result = newCarboElement;
                }
            
                return result;
        }

        /// <summary>
        /// This is the main function to form a carbo element based on a Revit Input.
        /// </summary>
        /// <param name="doc"></param>
        /// <param name="el"></param>
        /// <param name="materialIds"></param>
        /// <param name="settings"></param>
        /// <returns></returns>
        [Obsolete("This is a very slow method for some reason as it contructs a list for each item, so don't even think about using this")]
        internal static List<CarboElement> getNewCarboElement(Document doc, Element el, CarboGroupSettings settings)
        {
            
            List<CarboElement> result = new List<CarboElement>();

            ICollection<ElementId> MaterialIds = el.GetMaterialIds(false);
            if (MaterialIds == null || MaterialIds.Count <= 0)
                return null;

            foreach (ElementId materialIds in MaterialIds)
            {
                CarboElement newCarboElement = new CarboElement();

                try
                {
                    newCarboElement = getNewElementProps(el, doc, settings);

                    string setImportedMaterialName;
                    double setVolume;

                    //MaterialName
                    setImportedMaterialName = doc.GetElement(materialIds).Name.ToString();

                    //Volume
                    double volumeCubicFt = el.GetMaterialVolume(materialIds);
                    setVolume = Utils.convertToCubicMtrs(volumeCubicFt);

                    //If it passed it matches all criteria:
                    newCarboElement.MaterialName = setImportedMaterialName;
                    newCarboElement.Volume = Math.Round(setVolume, 4);
                }
                catch
                {
                    newCarboElement = null;
                }

                if (newCarboElement != null && newCarboElement.Volume > 0)
                {
                    result.Add(newCarboElement);
                }
            }

            if (result != null && result.Count > 0)
            {
                return result;
            }
            else
                return null;

        }
        /*            
            categorylist.Add("(Revit) Category");
            categorylist.Add("Type Parameter");
            categorylist.Add("Instance Parameter");
        */
        /// <summary>
        /// Returns the category value based on inputs
        /// </summary>
        /// <param name="el">the element</param>
        /// <param name="type">the element type</param>
        /// <param name="searchString">the parameter type</param>
        /// <param name="doc">document</param>
        /// <param name="paramName">the name of the category parameter</param>

        /// <returns> category value based on inputs</returns>
        private static string getCategoryValue(Element el, ElementType type, string searchString, Document doc, string paramName = "")
        {
            string result = null;
            string testResult = null;

            try
            {

                Parameter carbonpar = null;

                if(searchString == "(Revit) Category")
                {
                    result = el.Category.Name.ToString();
                }
                else if (searchString == "Type Parameter")
                {
                    if (type != null)
                        carbonpar = type.LookupParameter(paramName);

                    if (carbonpar != null)
                    {
                        if (carbonpar.StorageType == StorageType.String)
                            testResult = carbonpar.AsString();
                    }
                }
                else
                {
                    carbonpar = el.LookupParameter(paramName);

                    if (carbonpar != null)
                    {
                        if (carbonpar.StorageType == StorageType.String)
                            testResult = carbonpar.AsString();
                    }
                }
                //empty parameters should be seen as null
                if (testResult == "")
                    testResult = null;

                //if no category could be found make sure the revit category is used:
                if(testResult != null)
                    result = testResult;
                else
                    result = el.Category.Name.ToString();

            }
            catch (Exception ex)
            {
                result = "Export Error";

            }
            return result;
        }

        /// <summary>
        /// Validates the elements and it's class;
        /// </summary>
        /// <param name="el"></param>
        /// <returns>True if the element can be extracted</returns>
        public static bool isElementReal(Element el)
        {
            bool result = false;

            if (!(el is FamilySymbol || el is Family))
            {
                if (!(el.Category == null))
                {
                    //Cheap test first. get_Geometry regenerates the element's geometry and is by far the
                    //most expensive call in this import, so only fall back to it when the element carries
                    //no Volume parameter. The operands used to be the other way around, which meant the
                    //geometry of every element in the view was extracted and then thrown away.
                    bool hasQuantity = el.LookupParameter("Volume") != null;

                    if (hasQuantity == false)
                    {
                        using (Options options = new Options())
                        using (GeometryElement geometry = el.get_Geometry(options))
                        {
                            hasQuantity = (geometry != null);
                        }
                    }

                    if (hasQuantity == true)
                    {
                        //Check if not of any forbidden categories such as runs:
                        bool isValidCategory = ValidCategory(el);

                        if (isValidCategory == true)
                            result = true;
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Some classes do not return a valid embodied carbon value, these need to be reviewed separately
        /// </summary>
        /// <param name="el"></param>
        /// <returns></returns>
        private static bool ValidCategory(Element el)
        {
            bool result = true;

            //Below is a list of categories that are "valid, as it contains geometry" but should not be included in the carbo calc.

            BuiltInCategory enumCategory = (BuiltInCategory)el.Category.Id.LongValue();

            if (enumCategory == BuiltInCategory.OST_StairsRuns)
            {
                result = false;
            }

            return result;
        }

        /// <summary>
        /// A method to extract ALL geometry from an element when it is valid but data is not ready availble such as Railings & Ramp Families
        /// </summary>
        /// <param name="doc">Document</param>
        /// <param name="el">Element TO scoop</param>
        /// <param name="settings">CarboGroupSettings</param>
        /// <returns> List<CarboElement> with geometry data</returns>
        internal static List<CarboElement> getGeometryElement(Document doc, Element el, CarboGroupSettings settings)
        {
            List<CarboElement> result = new List<CarboElement>();

            try
            {

                //First Attempt is using a parameter based volume:
                //The built in parameter first: "Volume" is the English display name, and on a
                //German or French Revit the lookup by name finds nothing.
                Parameter parameterVolume = el.get_Parameter(BuiltInParameter.HOST_VOLUME_COMPUTED);
                if (parameterVolume == null)
                    parameterVolume = el.LookupParameter("Volume");

                if ((parameterVolume != null))
                {
                    double elementVolume = Utils.convertToCubicMtrs(parameterVolume.AsDouble());
                    if (elementVolume > 0)
                    {
                        //The element's Volume is the whole element. It used to be given to every
                        //material in full, so a two material element came in at twice its volume.
                        //Each material now gets Revit's own volume for it, see CarboVolumeSplit.
                        Dictionary<string, double> materialVolumes = new Dictionary<string, double>();
                        Dictionary<string, string> materialCategories = new Dictionary<string, string>();

                        foreach (ElementId eid in el.GetMaterialIds(false))
                        {
                            Material material = doc.GetElement(eid) as Material;
                            if (material == null)
                                continue;

                            string materialName = material.Name;
                            string materialCategory = "";

                            if (material.MaterialClass != "")
                                materialCategory = material.MaterialClass;
                            else if (material.MaterialCategory != "")
                                materialCategory = material.MaterialCategory;

                            double materialVolume = Utils.convertToCubicMtrs(el.GetMaterialVolume(eid));

                            //Two material ids can carry the same name; they are one material here.
                            if (materialVolumes.ContainsKey(materialName))
                                materialVolumes[materialName] += materialVolume;
                            else
                                materialVolumes.Add(materialName, materialVolume);

                            materialCategories[materialName] = materialCategory;
                        }

                        //Null means several materials and no volume for any of them: the
                        //solids below are measured instead, each with its own material.
                        Dictionary<string, double> split = CarboVolumeSplit.Split(elementVolume, materialVolumes);

                        if (split != null)
                        {
                            foreach (KeyValuePair<string, double> part in split)
                                result = CarboRevitUtils.addToCarboElement(result, part.Key, materialCategories[part.Key], part.Value, el, doc, settings);
                        }
                    }

                    if (result.Count > 0)
                        return clearLayerCorrections(result);
                }

                //IF this doesnt return in volumes, use the geometry based volume:


                Options opt = new Options();
                opt.DetailLevel = ViewDetailLevel.Fine;

                GeometryElement geometry = el.get_Geometry(opt);

                //Nothing to measure is not an error.
                if (geometry == null)
                    return null;

                //Its own solids and those of the families in it: a railing can have rails of its
                //own and balusters from a family.
                List<Solid> lisofGeos = getSolids(geometry).ToList();

                if (lisofGeos.Count <= 0)
                    return null; //this is not a valid item


                bool noMaterial = false;

                foreach (Solid solidShape in lisofGeos)
                {
                    string materialName = "";
                    string materialCategory = "";

                    double volume = 0;

                    if (solidShape.Volume > 0)
                    {
                        volume = solidShape.Volume;

                        //Any kind of face: the first one of a round handrail or tube is curved,
                        //and asking for a flat one left the whole solid out.
                        Material faceMat = solidShape.Faces.Cast<Face>()
                            .Select(face => doc.GetElement(face.MaterialElementId) as Material)
                            .FirstOrDefault(material => material != null);

                        if (faceMat != null)
                        {
                            materialName = faceMat.Name;

                            if (faceMat.MaterialClass != "")
                                materialCategory = faceMat.MaterialClass;
                            else if(faceMat.MaterialCategory != "")
                                materialCategory = faceMat.MaterialCategory;
                        }
                        else
                        {
                            //there is a volume, but material is unknown
                            materialName = "Generic";
                            materialCategory = "Generic";
                            noMaterial = true;
                        }

                        if (volume > 0)
                            result = CarboRevitUtils.addToCarboElement(result, materialName, materialCategory, volume, el, doc, settings);

                    }
                }
                foreach (CarboElement cel in result)
                {
                    cel.Volume = Utils.convertToCubicMtrs(cel.Volume);
                }

                if (noMaterial == true && result.Count > 0)
                    report.AddNoMaterial(el.Id.LongValue(), el.Category.Name);

                return clearLayerCorrections(result);
            }
            catch (Exception ex)
            {
                report.Unread.Add(el.Id.LongValue());
            }

             return null;

        }

        /// <summary>Every solid with a volume, the ones inside nested families included.</summary>
        private static IEnumerable<Solid> getSolids(GeometryElement geometry)
        {
            foreach (GeometryObject item in geometry)
            {
                Solid solid = item as Solid;
                GeometryInstance instance = item as GeometryInstance;

                if (solid != null && solid.Volume > 0)
                    yield return solid;

                GeometryElement inside = instance == null ? null : instance.GetInstanceGeometry();

                if (inside != null)
                {
                    foreach (Solid inner in getSolids(inside))
                        yield return inner;
                }
            }
        }

        /// <summary>
        /// An element that has a volume but no material in Revit, or null when it has no volume,
        /// is not a building element, or is left out by the phase settings. It used to be
        /// skipped, which took a floor "By Category" out of the total without a word.
        /// </summary>
        internal static CarboElement getElementWithoutMaterial(Document doc, Element el, CarboGroupSettings settings)
        {
            if (el.Category.CategoryType != CategoryType.Model || el.Category.HasMaterialQuantities == false)
                return null;

            //A mass is a study volume, not something that is built.
            if ((BuiltInCategory)el.Category.Id.LongValue() == BuiltInCategory.OST_Mass)
                return null;

            Parameter volume = el.get_Parameter(BuiltInParameter.HOST_VOLUME_COMPUTED);

            if (volume == null || volume.AsDouble() <= 0)
                return null;

            CarboElement result = getNewElementProps(el, doc, settings);

            if (result == null)
                return null;

            Parameter area = el.get_Parameter(BuiltInParameter.HOST_AREA_COMPUTED);

            result.MaterialName = CarboImportReport.NoMaterialName;
            result.Volume = Math.Round(Utils.convertToCubicMtrs(volume.AsDouble()), 4);
            result.Area = area == null ? 0 : Math.Round(Utils.convertToSqreMtrs(area.AsDouble()), 4);

            clearLayerCorrections(new List<CarboElement> { result });
            report.AddNoMaterial(result.Id, el.Category.Name);

            return result;
        }

        /// <summary>
        /// The selected elements, each once, with the members of a selected model group or
        /// assembly in place of the group itself: Revit selects the group, not what is in it.
        /// </summary>
        internal static List<Element> getSelectedElements(Document doc, IEnumerable<ElementId> selection)
        {
            List<Element> result = new List<Element>();
            HashSet<long> seen = new HashSet<long>();
            Stack<ElementId> toRead = new Stack<ElementId>(selection.Reverse());

            while (toRead.Count > 0)
            {
                ElementId id = toRead.Pop();
                Element el = doc.GetElement(id);

                if (el == null || seen.Add(id.LongValue()) == false)
                    continue;

                Group group = el as Group;
                AssemblyInstance assembly = el as AssemblyInstance;

                if (group == null && assembly == null)
                {
                    result.Add(el);
                    continue;
                }

                foreach (ElementId member in group != null ? group.GetMemberIds() : assembly.GetMemberIds())
                    toRead.Push(member);
            }

            return result;
        }

        /// <summary>
        /// Turns a layered correction ("[1]*0.30;[2]*0.20", see CarboLayerCorrection) into the
        /// ordinary correction of the one material this CarboElement holds. Any other correction
        /// is left exactly as it was read.
        ///
        /// The layers come from the compound structure of the element's type: walls, floors,
        /// roofs and ceilings. An element without one has no layers, so a layered formula on it
        /// corrects nothing.
        /// </summary>
        private static void applyLayerCorrection(Document doc, Element el, CarboElement carboElement, string materialKey)
        {
            if (carboElement == null || CarboLayerCorrection.IsLayered(carboElement.Correction) == false)
                return;

            List<string> layerMaterials = null;
            List<double> layerWidths = null;

            try
            {
                HostObjAttributes hostType = doc.GetElement(el.GetTypeId()) as HostObjAttributes;
                CompoundStructure structure = hostType?.GetCompoundStructure();

                if (structure != null)
                {
                    layerMaterials = new List<string>();
                    layerWidths = new List<double>();

                    foreach (CompoundStructureLayer layer in structure.GetLayers())
                    {
                        layerMaterials.Add(layer.MaterialId.LongValue().ToString());
                        layerWidths.Add(layer.Width);
                    }
                }
            }
            catch
            {
                layerMaterials = null;
                layerWidths = null;
            }

            carboElement.Correction = CarboLayerCorrection.ForMaterial(carboElement.Correction, layerMaterials, layerWidths, materialKey);
        }

        /// <summary>
        /// The elements read from their geometry (railings, ramps, curtain panels and the like)
        /// have no layers, so a layered correction on them applies to nothing. Cleared rather
        /// than left as text no expression can be made of, which would still mark the group
        /// "Corrected".
        /// </summary>
        private static List<CarboElement> clearLayerCorrections(List<CarboElement> elements)
        {
            if (elements == null)
                return elements;

            foreach (CarboElement element in elements)
            {
                if (CarboLayerCorrection.IsLayered(element.Correction))
                    element.Correction = "";
            }

            return elements;
        }

        private static List<CarboElement> addToCarboElement(List<CarboElement> result, string materialName,string materialCategoryName, double volume, Element el, Document doc, CarboGroupSettings settings)
        {
            if(result.Count > 0)
            {
                foreach(CarboElement carboElement in result)
                {
                    if (carboElement.MaterialName == materialName)
                    {
                        carboElement.Volume += volume;
                        return result;
                    }
                }
            }

            //first item or not found; new element added to list;
            CarboElement newElement = getNewElementProps(el, doc, settings);

            if (newElement != null)
            {
                newElement.MaterialName = materialName;
                newElement.Volume = volume;

                result.Add(newElement);
            }

            return result;

        }

        /// <summary>
        /// Extracts all data from a revit element apart from volume and material.
        /// </summary>
        /// <param name="el">Element</param>
        /// <param name="doc">Document</param>
        /// <param name="settings">CarboGroupSettings</param>
        /// <returns>CarboElement with no volume or material</returns>
        private static CarboElement getNewElementProps(Element el, Document doc, CarboGroupSettings settings)
        {
            CarboElement newCarboElement = new CarboElement();
            try
            {
                long setId;
                string setGUID = "";
                string setName;
                string setCategory;
                string setSubCategory;
                string additionalParameter;
                double setLevel;
                string levelname;
                bool setIsDemolished;
                bool setIsSubstructure;
                bool setIsExisting;
                //int layernr;
                //new ones to add:
                string grade;
                double rcDensity;
                string correction;
                
                double area;

                //Get Phasing;
                Phase elCreatedPhase = doc.GetElement(el.CreatedPhaseId) as Phase;
                Phase elDemoPhase = doc.GetElement(el.DemolishedPhaseId) as Phase;

                newCarboElement.isDemolished = false;

                if (elDemoPhase != null)
                {
                    setIsDemolished = true;
                }
                else
                {
                    setIsDemolished = false;
                }

                //Not every element has a created phase. One without is taken as new.
                if (elCreatedPhase != null && elCreatedPhase.Name == settings.ExistingPhaseName)
                {
                    setIsExisting = true;
                }
                else
                {
                    setIsExisting = false;
                }

                //Is demolished
                if (setIsDemolished == true)
                {
                    if (settings.IncludeDemo == false)
                        return null; //don't make a element
                }

                //Is existing and retained
                if (setIsExisting == true)
                {
                    if (settings.IncludeExisting == false)
                        return null; //don't make a element
                }

                //Id:
                setId = el.Id.LongValue();
                setGUID = el.UniqueId;

                //Name (Type)
                ElementId elId = el.GetTypeId();
                ElementType type = doc.GetElement(elId) as ElementType;
                if (type != null)
                    setName = type.Name;
                else
                    setName = "Revit System Element";

                //GetDensity
                Parameter paramMaterial = el.get_Parameter(BuiltInParameter.STRUCTURAL_MATERIAL_PARAM);
                if (paramMaterial != null)
                {
                    Material material = doc.GetElement(paramMaterial.AsElementId()) as Material;
                    if (material != null)
                    {
                        PropertySetElement property = doc.GetElement(material.StructuralAssetId) as PropertySetElement;
                        if (property != null)
                        {
                            Parameter paramDensity = property.get_Parameter(BuiltInParameter.PHY_MATERIAL_PARAM_STRUCTURAL_DENSITY);
                            if (paramDensity != null)
                            {
                                double density = paramDensity.AsDouble();
                                newCarboElement.Density = density;
                            }
                        }
                    }
                }

                //Get the right Category name
                setCategory = getCategoryValue(el, type, settings.CategoryName, doc, settings.CategoryParamName);

                //SubCategory (Not used at the moment)
                setSubCategory = "";

                //Get Additional Parameter:
                additionalParameter = getParametervalue(el, settings.AdditionalParameterElementType,settings.AdditionalParameter);

                //Not read when it is switched off, a name can still be filled in then.
                grade = settings.IncludeGradeParameter == true
                    ? getParametervalue(el, settings.GradeParameterType, settings.GradeParameterName) : "";
                rcDensity = getRCDensityValue(el, settings.RCParameterType, settings.RCParameterName);
                correction = settings.IncludeCorrectionParameter == true
                    ? getParametervalue(el, settings.CorrectionParameterType, settings.CorrectionParameterName) : "";

                //Get the level (in meter)

                Level lvl = doc.GetElement(el.LevelId) as Level;
                if (lvl != null)
                {
                    levelname = lvl.Name;
                    setLevel = Convert.ToDouble((lvl.Elevation) * 304.8);
                }
                else
                {
                    Parameter levelParam = el.LookupParameter("Reference Level");
                    Parameter levelValueParam = el.LookupParameter("Reference Level Elevation");


                    if (levelParam != null && levelValueParam != null)
                    {
                        levelname = levelParam.AsValueString();
                        setLevel = Convert.ToDouble((levelValueParam.AsDouble()) * 304.8);
                    }
                    else
                    { 
                    setLevel = 0;
                    levelname = "";
                    }
                }



                //Makepass;

                //Is Substructure
                setIsSubstructure = false;

                if (settings.SubStructureParamType.ToLower().Contains("workset"))
                {
                    Parameter worksetvalue = el.LookupParameter("Workset");

                    if(worksetvalue != null)
                    {
                        string worksetName = worksetvalue.AsValueString().ToLower();

                        if (worksetName.Contains(settings.SubStructureParamName.ToLower()))
                            {
                            //substructure workset
                            setIsSubstructure = true;
                        }
                    }
                }
                else
                {
                    //Check a boolean parameter
                    Parameter substructParam = el.LookupParameter(settings.SubStructureParamName);
                    if (substructParam != null)
                    {
                        if (substructParam.StorageType == StorageType.Integer)
                        {
                            if (substructParam.AsInteger() == 1)
                                setIsSubstructure = true;
                        }
                    }
                }

                //Structural Foundations are always substructre:
                BuiltInCategory enumCategory = (BuiltInCategory)el.Category.Id.LongValue();

                if (enumCategory == BuiltInCategory.OST_StructuralFoundation)
                    setIsSubstructure = true;

                //If it passed it matches all criteria:
                newCarboElement.Id = setId;
                newCarboElement.GUID = setGUID;
                newCarboElement.Name = setName;
                newCarboElement.Category = setCategory;
                newCarboElement.SubCategory = setSubCategory;
                newCarboElement.LevelName = levelname;
                newCarboElement.Level = Math.Round(setLevel, 3);

                newCarboElement.isDemolished = setIsDemolished;
                newCarboElement.isExisting = setIsExisting;
                newCarboElement.isSubstructure = setIsSubstructure;
                newCarboElement.includeInCalc = true;

                newCarboElement.AdditionalData = additionalParameter;
                newCarboElement.Grade = grade;
                newCarboElement.rcDensity = rcDensity;
                newCarboElement.Correction = correction;

                return newCarboElement;
            }
            catch (Exception ex)
            {
                //Null also means "left out by the phase settings", so this one is recorded.
                report.Unread.Add(el.Id.LongValue());
                return null;
            }
        }

        /// <summary>What the import that is running could not take in as it was.</summary>
        internal static CarboImportReport report = new CarboImportReport();

        /// <summary>
        /// The per-element reinforcement density override, in kg/m³. 0 when the element does
        /// not carry one, which is the usual case.
        ///
        /// WHY THIS IS NOT getParametervalue
        ///
        /// It used to be, with Utils.ConvertMeToDouble over the result. getParametervalue
        /// returns AsValueString for anything that is not text, and AsValueString puts the
        /// unit on the end: the CLC_RCDensity shared parameter is a Mass Density, so it came
        /// back as "150.00 kg/m³", out of which ConvertMeToDouble reads no number at all.
        /// Every element carrying the parameter therefore imported an override of 0 and fell
        /// back to the category mapping table without saying so.
        ///
        /// UNITS
        ///
        /// Everything downstream is kg/m³ - the mapping table, the correction expression
        /// CarboGroup.getRCGroup builds, and the group description. Revit stores mass density
        /// internally in kg per cubic FOOT, so reading AsDouble and calling it kg/m³ would be
        /// out by a factor of 35.3. The conversion is done by the API rather than by a factor
        /// written here, so a model whose density units are set to lb/ft³ gives the same
        /// answer as one set to kg/m³. A plain Number parameter, which is what a model set up
        /// before CLC_RCDensity existed will be using, has no unit to convert and is taken as
        /// kg/m³ exactly as typed.
        ///
        /// ONLY A REAL VALUE COUNTS
        ///
        /// 0 means "nothing specified here", and getRCGroup then uses the category mapping
        /// table - which is the point of the table. A blank parameter, a parameter this model
        /// does not have, and a negative figure all come back as 0 for that reason: none of
        /// them is a quantity of rebar somebody chose.
        /// </summary>
        private static double getRCDensityValue(Element el, string rcParameterType, string rcParameterName)
        {
            try
            {
                if (string.IsNullOrEmpty(rcParameterName) || string.IsNullOrEmpty(rcParameterType))
                    return 0;

                Parameter parameterToSnoop;

                if (rcParameterType.ToLower().Contains("type"))
                {
                    ElementId elId = el.GetTypeId();
                    ElementType type = el.Document.GetElement(elId) as ElementType;

                    parameterToSnoop = type == null ? null : type.LookupParameter(rcParameterName);
                }
                else
                {
                    parameterToSnoop = el.LookupParameter(rcParameterName);
                }

                //HasValue, not just null: an unfilled numeric parameter answers AsDouble with
                //0 either way, but a text one answers AsString with null.
                if (parameterToSnoop == null || parameterToSnoop.HasValue == false)
                    return 0;

                double result;

                switch (parameterToSnoop.StorageType)
                {
                    case StorageType.Double:
                        result = getKilogramsPerCubicMetre(parameterToSnoop);
                        break;

                    case StorageType.Integer:
                        result = parameterToSnoop.AsInteger();
                        break;

                    case StorageType.String:
                        //The settings let any parameter be named here, and a model that
                        //predates CLC_RCDensity will be using a plain text one.
                        result = Utils.ConvertMeToDouble(parameterToSnoop.AsString());
                        break;

                    default:
                        return 0;
                }

                if (double.IsNaN(result) || double.IsInfinity(result) || result <= 0)
                    return 0;

                //A thousandth of a kg/m³ is nothing as a quantity of rebar, and the figure is
                //shown to the user twice - in the group description and inside the correction
                //expression getRCGroup builds. Rounding keeps a conversion's floating point
                //tail out of both rather than reporting "149.99999999999997 kg/m³".
                return Math.Round(result, 3);
            }
            catch (Exception)
            {
                return 0;
            }
        }

        /// <summary>
        /// A numeric parameter's value in kg/m³. See getRCDensityValue for why the API does
        /// the conversion rather than a factor.
        /// </summary>
        private static double getKilogramsPerCubicMetre(Parameter parameter)
        {
            double value = parameter.AsDouble();

            try
            {
                ForgeTypeId spec = parameter.Definition == null ? null : parameter.Definition.GetDataType();

                //Nothing to convert out of, so the stored figure is the figure.
                if (spec == null || UnitUtils.IsMeasurableSpec(spec) == false)
                    return value;

                //A density, which CLC_RCDensity is. Revit stores mass density internally in
                //kg/ft³, so this is a factor of 35.3 and not a formality.
                if (UnitUtils.IsValidUnit(spec, UnitTypeId.KilogramsPerCubicMeter) == true)
                    return UnitUtils.ConvertFromInternalUnits(value, UnitTypeId.KilogramsPerCubicMeter);

                //Not a density. The settings do not stop a Number or a Length being named
                //here, and nothing can be converted into kg/m³ from one, so the figure the
                //user sees in Revit is the closest reading of what they meant by typing it.
                //Number is the common case and its unit is General, for which this is the
                //identity - so a plain numeric parameter comes through exactly as typed.
                return UnitUtils.ConvertFromInternalUnits(value, parameter.GetUnitTypeId());
            }
            catch (Exception)
            {
                return value;
            }
        }

        private static string getParametervalue(Element el, string gradeParameterType, string gradeParameterName)
        {
            string result = "";

            try
            {
                if (gradeParameterName != "" && gradeParameterType != "")
                {
                    Parameter parameterToSnoop = null;

                    if (gradeParameterType.ToLower().Contains("type"))
                    {
                        //use a type parameter
                        ElementId elId = el.GetTypeId();
                        ElementType type = el.Document.GetElement(elId) as ElementType;

                        parameterToSnoop = type.LookupParameter(gradeParameterName);
                    }
                    else
                    {
                        //Is Instance Parameter
                        parameterToSnoop = el.LookupParameter(gradeParameterName);
                    }

                    if (parameterToSnoop != null)
                    {
                        if (parameterToSnoop.StorageType == StorageType.String)
                            result = parameterToSnoop.AsString();
                        else
                            result = parameterToSnoop.AsValueString();
                        
                        if(result != null)
                            return result;
                    }
                    else
                    {
                        result = "";
                    }

                }
                else
                {
                    //not required / no value;
                    return "";
                }
            }
            catch (Exception ex)
            {
                return "";
            }
            return "";
        }

        public static bool IsWindowOpen<T>(string name = "") where T : Window
        {
            if (Application.Current != null)
            {
                return string.IsNullOrEmpty(name)
                   ? Application.Current.Windows.OfType<T>().Any()
                   : Application.Current.Windows.OfType<T>().Any(w => w.Name.Equals(name));
            }
            else
                return false;
        }
        

    }
}

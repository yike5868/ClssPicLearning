using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ClssPicLearning.Models
{
    public class LabelModel
    {
        public string LabelName { get; set; }

        public ObservableCollection<string> ImagePaths { get; set; }

        public LabelModel(string name)
        {
            LabelName = name;
            ImagePaths = new ObservableCollection<string>();
        }
    }
}

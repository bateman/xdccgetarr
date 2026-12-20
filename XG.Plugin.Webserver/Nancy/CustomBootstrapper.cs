// 
//  CustomBootstrapper.cs
//  This file is part of XG - XDCC Grabscher
//  http://www.larsformella.de/lang/en/portfolio/programme-software/xg
//
//  Author:
//       Lars Formella <ich@larsformella.de>
// 
//  Copyright (c) 2012 Lars Formella
// 
//  This program is free software; you can redistribute it and/or modify
//  it under the terms of the GNU General Public License as published by
//  the Free Software Foundation; either version 2 of the License, or
//  (at your option) any later version.
// 
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
//  GNU General Public License for more details.
// 
//  You should have received a copy of the GNU General Public License
//  along with this program; if not, write to the Free Software
//  Foundation, Inc., 59 Temple Place, Suite 330, Boston, MA 02111-1307 USA
//  

using Nancy;
using Nancy.Conventions;
using Nancy.Serialization.JsonNet;

namespace XG.Plugin.Webserver.Nancy
{
	public class CustomBootstrapper : DefaultNancyBootstrapper
	{
		// no favicon.ico of Nancy's: the new UI links its own icons
		protected override byte[] FavIcon
		{
			get { return null; }
		}

		// Json.NET honours [JsonIgnore]; Nancy's built-in serializer walks into XG's domain
		// objects, hits their parent/child cycle after the headers were sent and the request
		// hangs. Referencing the serializer here also makes sure its assembly is deployed.
		protected override NancyInternalConfiguration InternalConfiguration
		{
			get
			{
				return NancyInternalConfiguration.WithOverrides(c =>
				{
					// Nancy also discovers it by scanning, it must only be listed once
					c.Serializers.Remove(typeof(JsonNetSerializer));
					c.Serializers.Insert(0, typeof(JsonNetSerializer));
				});
			}
		}

		protected override void ConfigureConventions(NancyConventions nancyConventions)
		{
			base.ConfigureConventions(nancyConventions);

			// the new UI's files (UiModule)
			nancyConventions.StaticContentsConventions.Add(StaticContentConventionBuilder.AddDirectory(UiModule.BasePath, UiModule.Folder));
		}
	}
}
